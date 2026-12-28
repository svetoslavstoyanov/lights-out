import { createServer, type Server } from "node:http";
import type { AddressInfo } from "node:net";
import { json } from "node:stream/consumers";
import { afterEach, beforeEach, expect, it, vi } from "vite-plus/test";
import type { RequestEvent } from "./$types";
import { actions, load } from "./+page.server.ts";
import { m } from "#lib/paraglide/messages.js";
import { missingApi } from "#lib/server/test-api.ts";
import { createTrace } from "#lib/server/trace.ts";

const settings = vi.hoisted(() => ({ API_INTERNAL_URL: "", WEB_URL: "https://example.com" }));
vi.mock("$app/env/private", () => settings);

const email = "name@example.com";

let server: Server | undefined;
let received: unknown[] = [];
let log = vi.spyOn(console, "log");
beforeEach(() => {
  received = [];
  log = vi.spyOn(console, "log").mockImplementation(() => {});
});
afterEach(() => {
  vi.restoreAllMocks();
  server?.close();
  server?.closeAllConnections();
});

/** Starts an API that keeps what it gets and answers like this. */
async function answer(status: number, error?: object): Promise<void> {
  const started = createServer(async (request, response) => {
    received.push([request.url, await json(request)]);
    response.writeHead(status, { "content-type": "application/problem+json" });
    response.end(error && JSON.stringify({ status, traceId: "0".repeat(32), ...error }));
  });
  server = started;
  await new Promise<void>((done) => started.listen(0, "127.0.0.1", done));
  settings.API_INTERNAL_URL = `http://127.0.0.1:${(started.address() as AddressInfo).port}`;
}

/** Sends the form with this address, which must not be in the log. */
async function send(typed: string) {
  const event = {
    request: new Request("https://example.com/forgot-password", {
      method: "POST",
      body: new URLSearchParams({ email: typed }),
    }),
    cookies: { get: () => undefined },
    getClientAddress: () => "192.0.2.1",
    locals: createTrace(),
  };
  const result = await actions.default(event as unknown as RequestEvent);
  expect(JSON.stringify(log.mock.calls)).not.toContain(typed || email);
  return result;
}

it("keeps the page out of the browser's store", () => {
  const setHeaders = vi.fn<(headers: Record<string, string>) => void>();
  load({ setHeaders } as never);
  expect(setHeaders.mock.calls).toEqual([[{ "cache-control": "no-store" }]]);
});

it("asks for the email, and keeps the address so that a mistake can be seen", async () => {
  await answer(202);

  expect(await send(email)).toEqual({ sent: true, values: { email } });
  expect(received).toEqual([["/api/v1/password-reset-emails", { email }]]);
});

it.each([
  ["", m.error_field_required()],
  ["name@example", m.error_field_invalid_email()],
  [`${"a".repeat(250)}@test.example`, m.error_field_too_long()],
])("finds a wrong address without the API: %j", async (typed, text) => {
  await answer(202);

  expect(await send(typed)).toMatchObject({
    status: 400,
    data: {
      code: "validation_failed",
      message: m.error_validation_failed(),
      errors: { email: [text] },
      values: { email: typed },
    },
  });
  expect(received).toEqual([]);
});

it("shows what the API finds wrong with the address", async () => {
  await answer(400, { code: "validation_failed", errors: { email: ["invalid_email"] } });

  expect(await send(email)).toMatchObject({
    status: 400,
    data: { errors: { email: [m.error_field_invalid_email()] }, values: { email } },
  });
});

it("says when to try again after too many requests", async () => {
  await answer(429, { code: "too_many_requests", retryAfter: 90 });

  expect(await send(email)).toMatchObject({
    status: 429,
    data: {
      code: "too_many_requests",
      message: "Too many attempts. Please try again in 2 minutes.",
      errors: {},
      values: { email },
    },
  });
});

it("keeps the address when the API fails", async () => {
  await answer(500, { code: "internal_error" });

  expect(await send(email)).toMatchObject({
    status: 500,
    data: { message: m.error_internal_error(), errors: {}, values: { email } },
  });
});

it("keeps the address when the API cannot be reached", async () => {
  settings.API_INTERNAL_URL = missingApi;

  expect(await send(email)).toMatchObject({
    status: 503,
    data: { message: m.error_service_unavailable(), errors: {}, values: { email } },
  });
  expect(log).toHaveBeenCalledOnce();
});
