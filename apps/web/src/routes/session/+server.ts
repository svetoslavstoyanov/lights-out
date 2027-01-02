import { getSession, toResult } from "@lights-out/api-client";
import { json } from "@sveltejs/kit";
import { createRequestClient, getSessionCookieName } from "#lib/server/api.ts";
import { logApiError } from "#lib/server/errors.ts";
import type { RequestHandler } from "./$types";

// One visitor's answer must never be shown to another.
const headers = { "cache-control": "no-store" };

/** Whether the visitor is logged in, for the header: specs/005-redesign/contracts/session-check.md. */
export const GET: RequestHandler = async (event) => {
  if (!event.cookies.get(getSessionCookieName())) return json({ loggedIn: false }, { headers });

  const client = createRequestClient(event, 3000);
  const { data, error, reason } = await toResult(getSession({ client }));
  if (error) {
    logApiError(event.locals.traceId, error, reason);
    return new Response(null, { status: 503, headers });
  }
  return json(data, { headers });
};
