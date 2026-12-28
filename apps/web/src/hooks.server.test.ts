import type { RequestEvent } from "@sveltejs/kit";
import type { CaughtError, ResolveOptions } from "@sveltejs/kit/hooks";
import { getLocale } from "#lib/paraglide/runtime.js";
import { afterEach, beforeEach, expect, it, vi } from "vite-plus/test";
import { handle, handleError } from "./hooks.server.ts";

const settings = vi.hoisted(() => ({ ENABLE_TEST_LANGUAGE: false, WEB_URL: "" }));
vi.mock("$app/env/private", () => settings);
const mode = vi.hoisted(() => ({ dev: false }));
vi.mock("$app/env", () => mode);

let log = vi.spyOn(console, "log");
beforeEach(() => {
  settings.ENABLE_TEST_LANGUAGE = false;
  mode.dev = false;
  log = vi.spyOn(console, "log").mockImplementation(() => {});
});
afterEach(() => vi.restoreAllMocks());

/** Everything written to standard output, one JSON value for each line. */
const lines = () => log.mock.calls.map(([line]) => JSON.parse(line));

interface Visit {
  url?: string;
  init?: RequestInit;
  route?: string | null;
}

function visit({ url = "http://localhost/", init, route = "/" }: Visit = {}) {
  const request = new Request(url, init);
  const cookies = {
    // No test sends more than one.
    get: () => request.headers.get("cookie")?.split("=")[1],
    delete: vi.fn(),
  };
  return { request, route: { id: route }, locals: {}, cookies } as unknown as RequestEvent;
}

/** A page with its language, and the language that its texts use. */
async function resolve(_event: RequestEvent, options?: ResolveOptions): Promise<Response> {
  const html = '<html lang="%lang%">' + getLocale();
  return new Response(await options?.transformPageChunk?.({ html, done: true }));
}

/** The page for a visitor with this language cookie, and what is done with the cookie. */
async function pageFor(language?: string) {
  const headers: HeadersInit =
    language === undefined ? {} : { cookie: `PARAGLIDE_LOCALE=${language}` };
  const event = visit({ init: { headers } });
  const page = await (await handle({ event, resolve })).text();
  return { page, removed: vi.mocked(event.cookies.delete).mock.calls };
}

const english = '<html lang="en">en';

it("uses English without a chosen language", async () => {
  expect(await pageFor()).toEqual({ page: english, removed: [] });
});

it("keeps the choice of a player language", async () => {
  expect(await pageFor("en")).toEqual({ page: english, removed: [] });
});

it("uses the test language where it is allowed, only for the request that asks for it", async () => {
  settings.ENABLE_TEST_LANGUAGE = true;

  expect(await Promise.all([pageFor("en-XA"), pageFor()])).toEqual([
    { page: '<html lang="en-XA">en-XA', removed: [] },
    { page: english, removed: [] },
  ]);
});

// The translation library also accepts other capital letters.
it.each(["en-XA", "EN-xa", "xx", "", "%E0%A4%A", "<script>"])(
  "answers in English and removes the choice %j when it is not allowed",
  async (language) => {
    const { page, removed } = await pageFor(language);

    expect(page).toBe(english);
    // Not `secure`: a browser ignores that on an address without HTTPS.
    expect(removed).toEqual([["PARAGLIDE_LOCALE", { path: "/", secure: false }]]);
  },
);

it("adds the protection headers to an answer, also to one whose headers cannot be changed", async () => {
  const answer = await handle({
    event: visit(),
    resolve: async () => Response.redirect("http://localhost/log-in", 303),
  });

  expect(answer.headers.get("x-content-type-options")).toBe("nosniff");
  expect(answer.headers.get("content-security-policy")).toContain("default-src 'none'");
  expect(lines()).toEqual([expect.objectContaining({ status: 303 })]);
});

/** What the answer to such a request says about storing it. */
async function cacheOf(method: string) {
  const answer = await handle({
    event: visit({ init: { method } }),
    resolve: async () => new Response(),
  });
  return answer.headers.get("cache-control");
}

// It may repeat what was typed, or the address with the token of a link. A page asks for this itself
// only when it is shown, and not for the data that a script gets or when the action fails.
it("keeps the answer to a form out of the browser's store, and leaves other answers alone", async () => {
  expect(await cacheOf("POST")).toBe("no-store");
  expect(await cacheOf("GET")).toBeNull();
});

it("writes one line for a request, with its route instead of its address", async () => {
  const event = visit({
    url: "http://localhost/laps/hidden7f3a?token=hidden7f3a",
    init: { method: "POST", headers: { authorization: "hidden7f3a" }, body: "hidden7f3a" },
    route: "/laps/[id]",
  });
  await handle({ event, resolve: async () => new Response(null, { status: 204 }) });

  expect(lines()).toEqual([
    {
      method: "POST",
      route: "/laps/[id]",
      status: 204,
      durationMs: expect.any(Number),
      traceId: event.locals.traceId,
    },
  ]);
});

it("writes null as the route of an unknown address", async () => {
  const event = visit({ url: "http://localhost/hidden7f3a", route: null });
  await handle({ event, resolve: async () => new Response(null, { status: 404 }) });

  expect(lines()).toEqual([expect.objectContaining({ route: null, status: 404 })]);
});

it("writes the line of a request that fails, with status 500", async () => {
  const failure = new Error("failed");
  const answer = handle({ event: visit(), resolve: () => Promise.reject(failure) });

  await expect(answer).rejects.toBe(failure);
  expect(lines()).toEqual([expect.objectContaining({ status: 500 })]);
});

it("gives each request its own trace ID before the page loads, never the visitor's", async () => {
  const sent = "4bf92f3577b34da6a3ce929d0e0e4736";
  const headers = { traceparent: `00-${sent}-00f067aa0ba902b7-01` };
  const seen: string[] = [];
  for (let count = 0; count < 2; count++) {
    const load = async (event: RequestEvent) => {
      seen.push(event.locals.traceId);
      expect(event.locals.traceparent).toContain(event.locals.traceId);
      return new Response();
    };
    await handle({ event: visit({ init: { headers } }), resolve: load });
  }

  expect(new Set([...seen, sent]).size).toBe(3);
  expect(lines().map((line) => line.traceId)).toEqual(seen);
});

it("writes an unexpected error with the trace ID of its request, without its message", () => {
  const printed = vi.spyOn(console, "error").mockImplementation(() => {});
  const event = visit({ url: "http://localhost/?token=hidden7f3a" });
  event.locals.traceId = "4bf92f3577b34da6a3ce929d0e0e4736";
  handleError({ kind: "unknown", error: new TypeError("hidden7f3a"), event });

  expect(lines()).toEqual([
    { traceId: event.locals.traceId, errors: [{ name: "TypeError", stack: expect.any(Array) }] },
  ]);
  expect(JSON.stringify(lines())).not.toContain("hidden7f3a");
  expect(printed).not.toHaveBeenCalled();
});

it("also prints an unexpected error in full during development", () => {
  mode.dev = true;
  const printed = vi.spyOn(console, "error").mockImplementation(() => {});
  const error = new TypeError("failed");
  handleError({ kind: "unknown", error, event: visit() });

  expect(printed.mock.calls).toEqual([[error]]);
  expect(lines()).toHaveLength(1);
});

it("writes nothing more about a page that does not exist", () => {
  const error = { status: 404, message: "Not Found" };
  handleError({ kind: "framework", error, event: visit({ route: null }) });

  expect(lines()).toEqual([]);
});

const caught: [string, CaughtError][] = [
  ["an unexpected error", { kind: "unknown", error: new TypeError("hidden7f3a") }],
  [
    "a page that does not exist",
    { kind: "framework", error: { status: 404, message: "hidden7f3a" } },
  ],
  ["a wrong method", { kind: "framework", error: { status: 405, message: "hidden7f3a" } }],
  ["an error of a page", { kind: "app", error: { status: 403, message: "hidden7f3a" } }],
];

it.each(caught)("gives the error page the trace ID of %s, and no text of it", (_, input) => {
  const event = visit();
  event.locals.traceId = "4bf92f3577b34da6a3ce929d0e0e4736";

  // SvelteKit fills in what is missing, so the text must be there. The status stays.
  expect(handleError({ ...input, event })).toEqual({
    message: "Something went wrong",
    traceId: event.locals.traceId,
  });
});
