import { createServer, type RequestListener, type Server } from "node:http";
import type { AddressInfo } from "node:net";
import { text } from "node:stream/consumers";
import { isHttpError, isRedirect, type RequestEvent } from "@sveltejs/kit";
import { afterEach, beforeEach, expect, it, vi } from "vite-plus/test";
import { handle, handleError } from "./hooks.server.ts";
import { actions, load } from "./routes/confirm-email/+page.server.ts";

// The token of an email link is a secret, and it is in the address of the page. These tests answer
// requests with the real hooks and the real page, and read every line that is written meanwhile.

const settings = vi.hoisted(() => ({ API_INTERNAL_URL: "", WEB_URL: "https://example.com" }));
vi.mock("$app/env/private", () => settings);
// As in production. During development, an unexpected error is also printed in full.
vi.mock("$app/env", () => ({ dev: false }));

const token = "hidden-token-7f3a";
const password = "hidden-password-7f3a";
const route = "/confirm-email";

let written: string[] = [];
let server: Server | undefined;
beforeEach(() => {
  written = [];
  for (const method of ["log", "info", "warn", "error", "debug"] as const) {
    vi.spyOn(console, method).mockImplementation((...values: unknown[]) => {
      written.push(values.map(String).join(" "));
    });
  }
});
afterEach(() => {
  vi.restoreAllMocks();
  server?.close();
  server?.closeAllConnections();
});

/** Starts an API that answers like this. */
async function answer(listener: RequestListener): Promise<void> {
  const started = createServer(listener);
  server = started;
  await new Promise<void>((done) => started.listen(0, "127.0.0.1", done));
  settings.API_INTERNAL_URL = `http://127.0.0.1:${(started.address() as AddressInfo).port}`;
}

const answerJson = (status: number, body: object) =>
  answer((_, response) => {
    response.writeHead(status, { "content-type": "application/problem+json" });
    response.end(JSON.stringify(body));
  });

const createError = (status: number, code: string) => ({ status, code, traceId: "0".repeat(32) });

/** Answers a request as SvelteKit does, and returns the status and the lines of the log. */
async function visit(method: "GET" | "POST", changes: Partial<RequestEvent> = {}) {
  const url = new URL(`https://example.com${route}?token=${token}`);
  const headers = { referer: url.href };
  const event = {
    url,
    request:
      method === "POST"
        ? new Request(url, { method: "POST", headers, body: new URLSearchParams({ password }) })
        : new Request(url, { headers }),
    route: { id: route },
    locals: {},
    setHeaders: () => {},
    cookies: { get: () => undefined },
    getClientAddress: () => "192.0.2.1",
    ...changes,
  } as never;
  const work = method === "POST" ? actions.default : load;

  const { status } = await handle({
    event,
    resolve: async () => {
      try {
        const result = await work(event);
        return new Response(null, { status: result && "status" in result ? result.status : 200 });
      } catch (error) {
        if (isRedirect(error)) return new Response(null, { status: error.status });
        if (isHttpError(error)) {
          await handleError({ kind: "app", error: error.body, event });
          return new Response(null, { status: error.status });
        }
        await handleError({ kind: "unknown", error, event });
        return new Response(null, { status: 500 });
      }
    },
  });
  for (const secret of [token, password]) expect(written.join("\n")).not.toContain(secret);
  return { status, lines: written.map((line) => JSON.parse(line)) };
}

/** The line about the request itself, which is always the last one. */
const requestLine = (method: string, status: number) =>
  expect.objectContaining({ method, route, status });

it("writes only the route when a link is opened", async () => {
  await answerJson(200, { state: "valid" });

  expect(await visit("GET")).toEqual({ status: 200, lines: [requestLine("GET", 200)] });
});

it("writes only the route when an address is confirmed", async () => {
  await answer((_, response) => void response.writeHead(204).end());

  expect(await visit("POST")).toEqual({ status: 303, lines: [requestLine("POST", 303)] });
});

it("writes only the route after a failed try", async () => {
  await answerJson(400, createError(400, "wrong_password"));

  expect(await visit("POST")).toEqual({ status: 400, lines: [requestLine("POST", 400)] });
});

const failures: [string, RequestListener, number][] = [
  [
    "fails",
    (_, response) => {
      response.writeHead(500, { "content-type": "application/problem+json" });
      response.end(JSON.stringify(createError(500, "internal_error")));
    },
    500,
  ],
  [
    "repeats what it got instead of an answer",
    async (request, response) => {
      const body = await text(request);
      response.writeHead(500, { "content-type": "application/json" }).end(`not JSON: ${body}`);
    },
    500,
  ],
  ["closes the connection", (request) => void request.socket.destroy(), 503],
];

it.each(failures)("writes no token when the API %s", async (_, listener, status) => {
  await answer(listener);

  for (const method of ["GET", "POST"] as const) {
    written = [];
    expect(await visit(method)).toEqual({
      status,
      lines: [expect.objectContaining({ errors: expect.any(Array) }), requestLine(method, status)],
    });
  }
});

function failWithToken(): never {
  throw new Error(`Failed at ${route}?token=${token}`, { cause: new Error(token) });
}

it.each(["GET", "POST"] as const)(
  "writes no token of an unexpected error whose message has it: %s",
  async (method) => {
    const { status, lines } = await visit(method, { getClientAddress: failWithToken });

    expect(status).toBe(500);
    expect(lines).toEqual([
      expect.objectContaining({
        errors: [expect.objectContaining({ name: "Error" }), expect.anything()],
      }),
      requestLine(method, 500),
    ]);
  },
);
