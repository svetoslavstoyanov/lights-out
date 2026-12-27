import type { RequestError } from "@lights-out/api-client";
import { error as fail } from "@sveltejs/kit";
import { errorMessage } from "#lib/errors.ts";

/** What the log says about one error. */
interface ErrorDescription {
  name: string;
  /** The places in the code, the innermost first. */
  stack: string[];
}

// `    at load (file:///app/server.js:10:5)`
const place = /^ +(at .+:\d+:\d+\)?)$/;

/**
 * Describes an error and its causes for the log. Their messages stay out, because they may repeat
 * an address, a password or a token. The places in the code are enough to find the problem.
 */
export function describeError(thrown: unknown): ErrorDescription[] {
  const errors: ErrorDescription[] = [];
  let current = thrown;
  // A cause can lead back to the same error.
  while (current instanceof Error && errors.length < 5) {
    const lines = current.stack?.split("\n") ?? [];
    errors.push({
      name: current.name,
      stack: lines.flatMap((line) => place.exec(line)?.[1] ?? []),
    });
    current = current.cause;
  }
  return errors.length > 0 ? errors : [{ name: typeof thrown, stack: [] }];
}

/**
 * Writes one line about a request to the API that failed. A visitor is not told why. The status of
 * the API and the kind of error are safe to log.
 */
export function logApiError(traceId: string, error: RequestError, reason: unknown): void {
  console.log(JSON.stringify({ traceId, apiStatus: error.status, errors: describeError(reason) }));
}

/** Shows the error page instead of a page that cannot be shown without an answer of the API. */
export function openErrorPage(traceId: string, error: RequestError, reason: unknown): never {
  logApiError(traceId, error, reason);
  if (error.code === "service_unavailable") fail(503, errorMessage, { code: error.code });
  // Not the status of the API, because a 404 would show that this page does not exist.
  fail(500, errorMessage);
}
