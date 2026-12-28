import { type EmailLinkState, resetPassword } from "@lights-out/api-client";
import { redirect } from "@sveltejs/kit";
import { findErrors } from "#lib/forms.ts";
import { checkLink, failedLinks, readToken } from "#lib/server/email-links.ts";
import { readText, refuse, sendForm } from "#lib/server/forms.ts";
import type { PageServerLoadEvent, RequestEvent } from "./$types";
import { resetPasswordRules } from "./rules.ts";

export function load(event: PageServerLoadEvent) {
  event.setHeaders({ "cache-control": "no-store" });
  return checkLink(event, "resetPassword");
}

export const actions = {
  default: async (event: RequestEvent) => {
    const token = readToken(event.url);
    if (!token) return { link: "unknown" as EmailLinkState };

    const password = readText(await event.request.formData(), "password");
    const errors = findErrors(resetPasswordRules, { password });
    if (Object.keys(errors).length > 0) return refuse({ errors, values: {} });

    const body = { token, password };
    const failed = await sendForm(event, (client) => resetPassword({ client, body }));
    if (!failed) redirect(303, "/log-in?done=reset");

    // Not a failed try: the page shows the same as when it opens with such a link.
    const link = failedLinks.get(failed.error.code);
    if (link) return { link };

    return refuse({ errors: failed.errors, values: {} }, failed.error);
  },
};
