import { logIn } from "@lights-out/api-client";
import { redirect } from "@sveltejs/kit";
import { findErrors } from "#lib/forms.ts";
import { readText, refuse, sendForm } from "#lib/server/forms.ts";
import { readReturnAddress } from "#lib/server/return-address.ts";
import { passSessionOn } from "#lib/server/session.ts";
import type { PageServerLoadEvent, RequestEvent } from "./$types";
import { logInRules } from "./rules.ts";

export function load({ setHeaders, url }: PageServerLoadEvent) {
  setHeaders({ "cache-control": "no-store" });
  const done = url.searchParams.get("done");
  return {
    /** Whether the visitor has just confirmed their email address. */
    confirmed: done === "confirmed",
    /** Whether the visitor has just set a new password. */
    reset: done === "reset",
    /** Whether the visitor wanted to see their account or a page below it. */
    needed: !!url.searchParams.get("next") && /^\/account(?:[/?]|$)/.test(readReturnAddress(url)),
  };
}

export const actions = {
  default: async (event: RequestEvent) => {
    const form = await event.request.formData();
    const values = { email: readText(form, "email"), stayLoggedIn: form.has("stayLoggedIn") };
    const body = { ...values, password: readText(form, "password") };

    const errors = findErrors(logInRules, body);
    if (Object.keys(errors).length > 0) return refuse({ errors, values });

    const failed = await sendForm(event, async (client) =>
      passSessionOn(event, await logIn({ client, body })),
    );
    if (!failed) redirect(303, readReturnAddress(event.url));

    return refuse({ errors: failed.errors, values }, failed.error);
  },
};
