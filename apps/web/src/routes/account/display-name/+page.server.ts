import { changeDisplayName } from "@lights-out/api-client";
import { redirect } from "@sveltejs/kit";
import { m } from "#lib/paraglide/messages.js";
import { askToLogIn, loadAccount } from "#lib/server/account.ts";
import { readText, refuse, sendForm } from "#lib/server/forms.ts";
import type { PageServerLoadEvent, RequestEvent } from "./$types";

/** The current name, which the field starts with. */
export async function load(
  event: PageServerLoadEvent,
): Promise<{ displayName: string | undefined }> {
  const loading = loadAccount(event);
  // This also runs after a failed try, if the form was sent before the scripts of the page had loaded.
  // The form has a message then, and neither the error page nor the login page may take its place.
  const account = await (event.request.method === "POST"
    ? loading.catch(() => undefined)
    : loading);
  return { displayName: account?.displayName };
}

/** The errors with a text that helps here. For any other, the player only knows that it failed. */
const explained = ["validation_failed", "too_many_requests"];

export const actions = {
  default: async (event: RequestEvent) => {
    // Not checked here: every submitted name counts towards the limit of the API.
    const body = { displayName: readText(await event.request.formData(), "displayName") };
    const failed = await sendForm(event, (client) => changeDisplayName({ client, body }));
    if (!failed) redirect(303, "/account?done=name");

    const { error, errors } = failed;
    if (error.code === "not_logged_in") askToLogIn(event);
    return refuse(
      { errors, values: body },
      error,
      explained.includes(error.code) ? undefined : m.change_display_name_failed(),
    );
  },
};
