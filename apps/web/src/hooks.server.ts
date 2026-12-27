import { dev } from "$app/env";
import { ENABLE_TEST_LANGUAGE } from "$app/env/private";
import type { Handle, HandleServerError } from "@sveltejs/kit/hooks";
import { errorMessage } from "#lib/errors.ts";
import { testLanguage } from "#lib/languages.ts";
import { baseLocale, cookieName, toLocale } from "#lib/paraglide/runtime.js";
import { paraglideMiddleware } from "#lib/paraglide/server.js";
import { describeError } from "#lib/server/errors.ts";
import { protect } from "#lib/server/headers.ts";
import { createTrace } from "#lib/server/trace.ts";

/** Answers in the language that the visitor has chosen, or in English. */
const answer: Handle = ({ event, resolve }) => {
  const choice = event.cookies.get(cookieName);
  const known = toLocale(choice);
  const allowed = known === testLanguage && !ENABLE_TEST_LANGUAGE ? undefined : known;
  if (choice !== undefined && !allowed) {
    // Otherwise, the page in the browser would still use it. The library writes this cookie without
    // `secure`, and a browser ignores a secure one on an address without HTTPS.
    event.cookies.delete(cookieName, { path: "/", secure: false });
  }

  // The library reads the language from a request, so it gets one with only the allowed language.
  const headers = { cookie: `${cookieName}=${allowed ?? baseLocale}` };
  return paraglideMiddleware(new Request(event.request.url, { headers }), ({ locale }) =>
    resolve(event, { transformPageChunk: ({ html }) => html.replace("%lang%", locale) }),
  );
};

/** Gives each request a trace ID, writes one line about it and protects its answer. */
export const handle: Handle = async (input) => {
  const { locals, request, route } = input.event;
  // Always a new one: a visitor must not choose what is written in the logs.
  Object.assign(locals, createTrace());

  const start = performance.now();
  // Stays when an error passes, because SvelteKit then answers 500 later.
  let status = 500;
  try {
    const response = protect(await answer(input));
    // The answer to a form may have what was typed. The page's own `load` does not always run.
    if (request.method === "POST") response.headers.set("cache-control", "no-store");
    status = response.status;
    return response;
  } finally {
    // The names are agreed in specs/001-project-setup/plan.md. The API uses the same. The address,
    // headers and body stay out, because they may hold passwords, tokens and personal data.
    const line = {
      method: request.method,
      route: route.id,
      status,
      durationMs: performance.now() - start,
      traceId: locals.traceId,
    };
    console.log(JSON.stringify(line));
  }
};

/**
 * Writes one line about an unexpected error, to find with the trace ID of its request. Without this,
 * SvelteKit prints the whole error. Other kinds, such as an unknown page, are only a status. The
 * error page gets the trace ID of every kind, because a visitor may send it to us.
 */
export const handleError: HandleServerError = ({ kind, error, event }) => {
  const { traceId } = event.locals;
  if (kind === "unknown") {
    console.log(JSON.stringify({ traceId, errors: describeError(error) }));
    // The developer needs the message too. Here it stays on their own computer.
    if (dev) console.error(error);
  }
  return { message: errorMessage, traceId };
};
