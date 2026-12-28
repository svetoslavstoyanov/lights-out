import { confirmEmail, type EmailLinkState } from "@lights-out/api-client";
import { redirect } from "@sveltejs/kit";
import { findErrors } from "#lib/forms.ts";
import { m } from "#lib/paraglide/messages.js";
import { checkLink, failedLinks, readToken } from "#lib/server/email-links.ts";
import { readText, refuse, sendForm } from "#lib/server/forms.ts";
import type { PageServerLoadEvent, RequestEvent } from "./$types";
import { confirmEmailRules } from "./rules.ts";

export function load(event: PageServerLoadEvent) {
  event.setHeaders({ "cache-control": "no-store" });
  return checkLink(event, "confirmEmail");
}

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
