import { changePassword } from "@lights-out/api-client";
import { redirect } from "@sveltejs/kit";
import { findErrors } from "#lib/forms.ts";
import { m } from "#lib/paraglide/messages.js";
import { askToLogIn, loadAccount } from "#lib/server/account.ts";
import { readText, refuse, sendForm } from "#lib/server/forms.ts";
import { passSessionOn } from "#lib/server/session.ts";
import type { PageServerLoadEvent, RequestEvent } from "./$types";
import { changePasswordRules } from "./rules.ts";

/** The email address is for password managers. Without it, the page still works. */
export async function load(event: PageServerLoadEvent): Promise<{ email: string | undefined }> {
  const loading = loadAccount(event);
  // This also runs after a failed try, if the form was sent before the scripts of the page had loaded.
  // The form has a message then, and neither the error page nor the login page may take its place.
  const account = await (event.request.method === "POST"
    ? loading.catch(() => undefined)
    : loading);
  return { email: account?.email };
}

/** The errors with a text that helps here. For any other, the player only knows that it failed. */
const explained = ["validation_failed", "login_locked", "too_many_requests"];

export const actions = {
  default: async (event: RequestEvent) => {
    const form = await event.request.formData();
    const body = {
      currentPassword: readText(form, "currentPassword"),
      newPassword: readText(form, "newPassword"),
    };
    const wrong = findErrors(changePasswordRules, body);
    if (Object.keys(wrong).length > 0) return refuse({ errors: wrong, values: {} });

    // The session goes on with a new key, so without its cookie the player would be logged out.
    const failed = await sendForm(event, async (client) =>
      passSessionOn(event, await changePassword({ client, body })),
    );
    if (!failed) redirect(303, "/account?done=password");

    const { error, errors } = failed;
    if (error.code === "not_logged_in") askToLogIn(event);
    if (error.code === "wrong_password") {
      const texts = [m.change_password_wrong_password()];
      return refuse({ errors: { currentPassword: texts }, values: {} });
    }
    return refuse(
      { errors, values: {} },
      error,
      explained.includes(error.code) ? undefined : m.change_password_failed(),
    );
  },
};
