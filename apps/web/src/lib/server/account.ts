import { type AccountDetails, getAccount, toResult } from "@lights-out/api-client";
import { redirect, type RequestEvent } from "@sveltejs/kit";
import { createRequestClient } from "./api.ts";
import { openErrorPage } from "./errors.ts";

/** Leads to the login page, and after logging in back to this private page. */
export function askToLogIn({ url }: Pick<RequestEvent, "url">): never {
  // Not 307: after a form that the browser sent itself, it would send that form again.
  redirect(303, `/log-in?next=${url.pathname}`);
}

/** Loads the account for a private page, which the browser must not keep. */
export async function loadAccount(
  event: Pick<RequestEvent, "cookies" | "getClientAddress" | "locals" | "setHeaders" | "url">,
): Promise<AccountDetails> {
  event.setHeaders({ "cache-control": "no-store" });

  const client = createRequestClient(event, 3000);
  const { data: account, error, reason } = await toResult(getAccount({ client }));
  if (!error) return account;

  if (error.code === "not_logged_in") askToLogIn(event);
  openErrorPage(event.locals.traceId, error, reason);
}
