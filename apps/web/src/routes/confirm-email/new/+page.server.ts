import { requestConfirmationEmail } from "@lights-out/api-client";
import { findErrors } from "#lib/forms.ts";
import { readText, refuse, sendForm } from "#lib/server/forms.ts";
import type { PageServerLoadEvent, RequestEvent } from "./$types";
import { newLinkRules } from "./rules.ts";

export function load({ setHeaders }: PageServerLoadEvent) {
  setHeaders({ "cache-control": "no-store" });
}

export const actions = {
  default: async (event: RequestEvent) => {
    const values = { email: readText(await event.request.formData(), "email") };

    const errors = findErrors(newLinkRules, values);
    if (Object.keys(errors).length > 0) return refuse({ errors, values });

    const failed = await sendForm(event, (client) =>
      requestConfirmationEmail({ client, body: values }),
    );
    if (failed) return refuse({ errors: failed.errors, values }, failed.error);

    // The same for every address, because it must not show who has an account.
    return { sent: true, values };
  },
};
