import type { Handle } from "@sveltejs/kit/hooks";
import { paraglideMiddleware } from "#lib/paraglide/server.js";
import { createTrace } from "#lib/server/trace.ts";

/** Answers in the language of the visitor. */
const answer: Handle = ({ event, resolve }) =>
  paraglideMiddleware(event.request, ({ locale }) =>
    resolve(event, { transformPageChunk: ({ html }) => html.replace("%lang%", locale) }),
  );

/** Gives each request a trace ID and writes one line about it. */
export const handle: Handle = async (input) => {
  const { locals, request, route } = input.event;
  // Always a new one: a visitor must not choose what is written in the logs.
  Object.assign(locals, createTrace());

  const start = performance.now();
  // Stays when an error passes, because SvelteKit then answers 500 later.
  let status = 500;
  try {
    const response = await answer(input);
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
