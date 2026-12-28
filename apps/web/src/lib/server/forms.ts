import { type RequestError, toResult } from "@lights-out/api-client";
import { fail, type RequestEvent } from "@sveltejs/kit";
import { getErrorMessage } from "#lib/errors.ts";
import { type FailedForm, type FieldErrors, toTexts } from "#lib/forms.ts";
import { createRequestClient } from "./api.ts";
import { logApiError } from "./errors.ts";

// Longer than for a page: the API may wait for a place to hash the password and for the database.
// If we gave up too early, the visitor would type everything again although it was saved.
const timeout = 10_000;

/** What was typed into a text field. A missing field is as empty as one without a text. */
export function readText(form: FormData, name: string): string {
  const value = form.get(name);
  return typeof value === "string" ? value : "";
}

/**
 * Sends a form to the API: `sendForm(event, (client) => signUp({ client, body }))`. Returns nothing
 * when it was accepted, and otherwise the error with the texts for its fields.
 */
export async function sendForm(
  event: Pick<RequestEvent, "cookies" | "getClientAddress" | "locals">,
  call: (client: ReturnType<typeof createRequestClient>) => Parameters<typeof toResult>[0],
): Promise<{ error: RequestError; errors: FieldErrors } | undefined> {
  const { error, reason } = await toResult(call(createRequestClient(event, timeout)));
  if (!error) return undefined;
  // Below 500, the API works and only refuses what the visitor sent.
  const isRefusal = error.status !== undefined && error.status < 500;
  if (!isRefusal || error.code === "unexpected_response") {
    logApiError(event.locals.traceId, error, reason);
  }
  const errors = Object.entries(error.errors ?? {}).map(([field, codes]) => [
    field,
    toTexts(field, codes),
  ]);
  return { error, errors: Object.fromEntries(errors) };
}

/**
 * The answer of an action when a form was not accepted, by our own rules or by the API. All of it
 * is in the page's HTML, so never give it the password. `message` is for a page with its own text.
 */
export function refuse<Shown extends Pick<FailedForm, "errors" | "values">>(
  shown: Shown,
  error: RequestError = { code: "validation_failed", status: 400 },
  message = getErrorMessage(error),
) {
  // Without an answer, or with one that makes no sense, the API is the one that failed.
  const status = error.status && error.status >= 400 ? error.status : 503;
  return fail(status, { code: error.code, message, ...shown });
}
