import { logOut } from "@lights-out/api-client";
import { redirect } from "@sveltejs/kit";
import { m } from "#lib/paraglide/messages.js";
import { loadAccount } from "#lib/server/account.ts";
import { refuse, sendForm } from "#lib/server/forms.ts";
import { passSessionOn, removeSession } from "#lib/server/session.ts";
import type { PageServerLoadEvent, RequestEvent } from "./$types";

export const load = async (event: PageServerLoadEvent) => ({
  account: await loadAccount(event),
  /** Whether the player has just changed the password. */
  passwordChanged: event.url.searchParams.get("done") === "password",
  /** Whether the player has just saved a display name. */
  nameChanged: event.url.searchParams.get("done") === "name",
});

export const actions = {
  /** Logs out. */
  default: async (event: RequestEvent) => {
    const failed = await sendForm(event, async (client) =>
      passSessionOn(event, await logOut({ client })),
    );
    if (failed) {
      const { error } = failed;
      // In every other case, the session may still exist, so the browser keeps its cookie.
      if (error.code !== "not_logged_in") {
        return refuse({ errors: {}, values: {} }, error, m.account_log_out_failed());
      }
      removeSession(event);
    }
    redirect(303, "/");
  },
};
