import {
  checkEmailLink,
  confirmEmail,
  type EmailLinkState,
  toResult,
} from "@lights-out/api-client";
import { zConfirmEmailRequest } from "@lights-out/api-client/rules";
import { error, redirect } from "@sveltejs/kit";
import { errorMessage } from "#lib/errors.ts";
import { findErrors } from "#lib/forms.ts";
import { m } from "#lib/paraglide/messages.js";
import { createRequestClient } from "#lib/server/api.ts";
import { logApiError } from "#lib/server/errors.ts";
import { readText, refuse, sendForm } from "#lib/server/forms.ts";
import type { PageServerLoadEvent, RequestEvent } from "./$types";
import { confirmEmailRules } from "./rules.ts";

/** The token of the link, or nothing when it is missing or too long to be one of ours. */
function readToken(url: URL): string | undefined {
  const { data } = zConfirmEmailRequest.shape.token.safeParse(url.searchParams.get("token"));
  return data || undefined;
}

export async function load(event: PageServerLoadEvent): Promise<{ link: EmailLinkState }> {
  event.setHeaders({ "cache-control": "no-store" });

  const token = readToken(event.url);
  if (!token) return { link: "unknown" };
  // The form was sent without JavaScript. The action has the news, and an error here would hide them.
  if (event.request.method === "POST") return { link: "valid" };

  const client = createRequestClient(event, 3000);
  const body = { token, purpose: "confirmEmail" as const };
  const { data, error: failure, reason } = await toResult(checkEmailLink({ client, body }));
  if (!failure) return { link: data.state };

  logApiError(event.locals.traceId, failure, reason);
  if (failure.code === "service_unavailable") {
    error(503, { message: errorMessage, code: failure.code });
  }
  // Not the status of the API, because a 404 would show that this page does not exist.
  error(500, errorMessage);
}

/** Why a link failed, by the codes in contracts/errors.md. */
const failedLinks = new Map<string, EmailLinkState>([
  ["link_unknown", "unknown"],
  ["link_used", "used"],
  ["link_replaced", "replaced"],
  ["link_expired", "expired"],
]);

export const actions = {
  default: async (event: RequestEvent) => {
    const token = readToken(event.url);
    if (!token) return { link: "unknown" as EmailLinkState };

    const password = readText(await event.request.formData(), "password");
    const errors = findErrors(confirmEmailRules, { password });
    if (Object.keys(errors).length > 0) return refuse({ errors, values: {} });

    const body = { token, password };
    const failed = await sendForm(event, (client) => confirmEmail({ client, body }));
    if (!failed) redirect(303, "/log-in?done=confirmed");

    // Not a failed try: the page shows the same as when it opens with such a link.
    const link = failedLinks.get(failed.error.code);
    if (link) return { link };

    return refuse(
      { errors: failed.errors, values: {} },
      failed.error,
      failed.error.code === "login_locked" ? m.confirm_email_locked() : undefined,
    );
  },
};
