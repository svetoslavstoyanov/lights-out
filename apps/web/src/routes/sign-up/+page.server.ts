import { signUp } from "@lights-out/api-client";
import { redirect } from "@sveltejs/kit";
import { findErrors } from "#lib/forms.ts";
import { legalVersions } from "#lib/legal.ts";
import { m } from "#lib/paraglide/messages.js";
import { getLocale } from "#lib/paraglide/runtime.js";
import { readText, refuse, sendForm } from "#lib/server/forms.ts";
import type { PageServerLoadEvent, RequestEvent } from "./$types";
import { signUpRules } from "./rules.ts";

export function load({ setHeaders }: PageServerLoadEvent) {
  setHeaders({ "cache-control": "no-store" });
  // From the server and not from a script that the browser may have kept since an older version.
  return { versions: legalVersions };
}

export const actions = {
  default: async (event: RequestEvent) => {
    const form = await event.request.formData();
    const accepted = form.has("accepted");
    // The hidden fields say which versions the visitor saw.
    const versions = {
      terms: readText(form, "termsVersion"),
      privacy: readText(form, "privacyVersion"),
    };
    const values = {
      email: readText(form, "email"),
      displayName: readText(form, "displayName"),
      isAtLeast16: form.has("isAtLeast16"),
      termsVersion: accepted ? versions.terms : "",
    };
    const body = {
      ...values,
      password: readText(form, "password"),
      privacyVersion: accepted ? versions.privacy : "",
      language: getLocale(),
    };

    const wrong = findErrors(signUpRules, body);
    const failed =
      Object.keys(wrong).length > 0
        ? { errors: wrong, error: undefined }
        : await sendForm(event, (client) => signUp({ client, body }));
    if (!failed) redirect(303, "/sign-up/sent");

    // Both documents have one checkbox and the same texts.
    const { termsVersion = [], privacyVersion = [], ...errors } = failed.errors;
    const legal = [...new Set([...termsVersion, ...privacyVersion])];
    if (legal.length > 0) errors.termsVersion = legal;
    // The page never gets the password back, so the visitor has to type it again.
    errors.password ??= [m.form_password_again()];

    // Whoever accepted an old version has not accepted the new one. In every other case, the page
    // must not say that the visitor accepted a version that they did not see.
    const isOutdated = accepted && legal.length > 0;
    return refuse(
      {
        errors,
        values: isOutdated ? { ...values, termsVersion: "" } : values,
        versions: isOutdated ? legalVersions : versions,
      },
      failed.error,
    );
  },
};
