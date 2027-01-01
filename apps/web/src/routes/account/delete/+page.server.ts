import { deleteAccount } from "@lights-out/api-client";
import { redirect } from "@sveltejs/kit";
import { m } from "#lib/paraglide/messages.js";
import { askToLogIn, loadAccount } from "#lib/server/account.ts";
import { readText, refuse, sendForm } from "#lib/server/forms.ts";
import { passSessionOn } from "#lib/server/session.ts";
import type { PageServerLoadEvent, RequestEvent } from "./$types";

export async function load(event: PageServerLoadEvent) {
  // This also runs after a failed try, if the form was sent before the scripts of the page had loaded.
  // The API has just checked the session then, and if it still fails, the error page would take the
  // place of the form and its message.
  if (event.request.method !== "POST") await loadAccount(event);
}

/** The errors with a text that helps here. For any other, the player only knows that it failed. */
const explained = ["validation_failed", "login_locked", "too_many_requests"];

export const actions = {
  default: async (event: RequestEvent) => {
    // Not checked here: the API looks at the session first, and without one the player must log in.
    const body = { password: readText(await event.request.formData(), "password") };
    const failed = await sendForm(event, async (client) =>
      passSessionOn(event, await deleteAccount({ client, body })),
    );
    if (!failed) redirect(303, "/account-deleted");

    const { error, errors } = failed;
    if (error.code === "not_logged_in") askToLogIn(event);
    if (error.code === "wrong_password") {
      return refuse({ errors: { password: [m.delete_account_wrong_password()] }, values: {} });
    }
    return refuse(
      { errors, values: {} },
      error,
      explained.includes(error.code) ? undefined : m.delete_account_failed(),
    );
  },
};
