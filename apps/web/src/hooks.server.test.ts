import type { RequestEvent } from "@sveltejs/kit";
import type { ResolveOptions } from "@sveltejs/kit/hooks";
import { afterEach, beforeEach, expect, it, vi } from "vite-plus/test";
import { handle } from "./hooks.server.ts";

let log = vi.spyOn(console, "log");
beforeEach(() => {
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
  return { request, route: { id: route }, locals: {} } as RequestEvent;
}

async function resolve(_event: RequestEvent, options?: ResolveOptions): Promise<Response> {
  const html = '<html lang="%lang%">';
  return new Response(await options?.transformPageChunk?.({ html, done: true }));
}

async function pageFor(cookie?: string): Promise<string> {
  const event = visit({ init: { headers: cookie ? { cookie } : {} } });
  return (await handle({ event, resolve })).text();
}

it("uses English without a chosen language", async () => {
  expect(await pageFor()).toBe('<html lang="en">');
});

it("uses the language from the cookie of each request", async () => {
  const pages = await Promise.all([pageFor("PARAGLIDE_LOCALE=en-XA"), pageFor()]);
  expect(pages).toEqual(['<html lang="en-XA">', '<html lang="en">']);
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
