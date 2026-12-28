import { getAccount, logOut, toResult } from "@lights-out/api-client";
import { redirect } from "@sveltejs/kit";
import { m } from "#lib/paraglide/messages.js";
import { createRequestClient } from "#lib/server/api.ts";
import { openErrorPage } from "#lib/server/errors.ts";
import { refuse, sendForm } from "#lib/server/forms.ts";
import { passSessionOn, removeSession } from "#lib/server/session.ts";
import type { PageServerLoadEvent, RequestEvent } from "./$types";

export async function load(event: PageServerLoadEvent) {
  event.setHeaders({ "cache-control": "no-store" });

  const client = createRequestClient(event, 3000);
  const { data: account, error, reason } = await toResult(getAccount({ client }));
  if (!error) return { account };

  // Not 307: after a try to log out without JavaScript, the browser would send that form again.
  if (error.code === "not_logged_in") redirect(303, "/log-in?next=/account");
  openErrorPage(event.locals.traceId, error, reason);
}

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
