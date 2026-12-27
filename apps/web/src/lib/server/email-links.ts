import { checkEmailLink, type EmailLinkState, toResult } from "@lights-out/api-client";
import { zEmailLinkCheckRequest } from "@lights-out/api-client/rules";
import type { RequestEvent } from "@sveltejs/kit";
import { createRequestClient } from "./api.ts";
import { openErrorPage } from "./errors.ts";

/** The token of the link, or nothing when it is missing or too long to be one of ours. */
export function readToken(url: URL): string | undefined {
  const { data } = zEmailLinkCheckRequest.shape.token.safeParse(url.searchParams.get("token"));
  return data || undefined;
}

/** The data of a page that a link in an email opens: whether the link works. */
export async function checkLink(
  event: Pick<RequestEvent, "cookies" | "getClientAddress" | "locals" | "request" | "url">,
  purpose: "confirmEmail" | "resetPassword",
): Promise<{ link: EmailLinkState }> {
  const token = readToken(event.url);
  if (!token) return { link: "unknown" };
  // The form was sent without JavaScript. The action has the news, and an error here would hide them.
  if (event.request.method === "POST") return { link: "valid" };

  const client = createRequestClient(event, 3000);
  const body = { token, purpose };
  const { data, error: failure, reason } = await toResult(checkEmailLink({ client, body }));
  if (!failure) return { link: data.state };

  openErrorPage(event.locals.traceId, failure, reason);
}

/** Why a link failed after sending, by the codes in contracts/errors.md. */
export const failedLinks = new Map<string, EmailLinkState>([
  ["link_unknown", "unknown"],
  ["link_used", "used"],
  ["link_replaced", "replaced"],
  ["link_expired", "expired"],
]);
