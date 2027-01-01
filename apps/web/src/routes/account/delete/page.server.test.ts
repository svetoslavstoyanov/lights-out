import { createServer, type Server } from "node:http";
import type { AddressInfo } from "node:net";
import { text } from "node:stream/consumers";
import { isRedirect } from "@sveltejs/kit";
import { afterEach, beforeEach, expect, it, vi } from "vite-plus/test";
import type { RequestEvent } from "./$types";
import { actions } from "./+page.server.ts";
import { m } from "#lib/paraglide/messages.js";
import { createCookies } from "#lib/server/test-cookies.ts";
import { createTrace } from "#lib/server/trace.ts";

const settings = vi.hoisted(() => ({ API_INTERNAL_URL: "", WEB_URL: "https://example.com" }));
vi.mock("$app/env/private", () => settings);

const password = "a hidden made-up password";
const cookie = "__Host-session=hidden-session";
const address = "https://example.com/account/delete";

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
async function answer(status: number, body?: object, headers = {}): Promise<void> {
  const started = createServer(async (request, response) => {
    received.push([request.method, request.url, request.headers.cookie, await text(request)]);
    response.writeHead(status, { "content-type": "application/json", ...headers });
    response.end(body && JSON.stringify(body));
  });
  server = started;
  await new Promise<void>((done) => started.listen(0, "127.0.0.1", done));
  settings.API_INTERNAL_URL = `http://127.0.0.1:${(started.address() as AddressInfo).port}`;
}

const refuseWith = (status: number, error: object) =>
  answer(status, { status, traceId: "0".repeat(32), ...error });

async function createEvent(fields: Record<string, string>) {
  const { cookies, readSent } = await createCookies(address, cookie);
  const event = {
    url: new URL(address),
    request: new Request(address, { method: "POST", body: new URLSearchParams(fields) }),
    cookies,
    getClientAddress: () => "192.0.2.1",
    locals: createTrace(),
  };
  return { event, readSent };
}

/** Whatever happens, neither the password nor the key may be in the page, a redirect or the log. */
const expectNoSecret = (result: unknown) =>
  expect(JSON.stringify([result, log.mock.calls])).not.toContain("hidden");

/** Sends the form of the page. */
async function send(fields: Record<string, string> = { password }) {
  const { event, readSent } = await createEvent(fields);
  const result: unknown = await actions
    .default(event as unknown as RequestEvent)
    .catch((thrown: unknown) => thrown);
  expectNoSecret(result);
  return { result, sent: readSent() };
}

it("leads to log in when the session ended while the form was open", async () => {
  await refuseWith(401, { code: "not_logged_in" });

  const { result } = await send();

  expect(isRedirect(result)).toBe(true);
  expect(result).toMatchObject({ status: 303, location: "/log-in?next=/account/delete" });
});

it("shows a wrong password at its field, with a text of its own", async () => {
  await refuseWith(400, { code: "wrong_password" });

  const { result, sent } = await send();

  expect(result).toMatchObject({ status: 400 });
  expect((result as { data: unknown }).data).toEqual({
    code: "validation_failed",
    message: m.error_validation_failed(),
    errors: { password: ["This is not your password. Please check it and try again."] },
    values: {},
  });
  expect(sent).toEqual([]);
});

// The API checks the session before the fields, so it must also get a form with a wrong field.
it.each([
  ["required", {}, "", m.error_field_required()],
  ["too_long", { password: "x".repeat(129) }, "x".repeat(129), m.error_field_password_too_long()],
])("leaves it to the API to find a wrong field: %s", async (code, fields, typed, message) => {
  await refuseWith(400, { code: "validation_failed", errors: { password: [code] } });

  const { result } = await send(fields as Record<string, string>);

  expect(result).toMatchObject({ status: 400 });
  expect((result as { data: unknown }).data).toEqual({
    code: "validation_failed",
    message: m.error_validation_failed(),
    errors: { password: [message] },
    values: {},
  });
  expect(received).toEqual([
    ["POST", "/api/v1/account-deletions", cookie, JSON.stringify({ password: typed })],
  ]);
});

const failed = "We could not confirm that your account was deleted. Please try again in a moment.";

it.each([
  [429, { code: "login_locked", retryAfter: 900 }, m.error_login_locked()],
  [
    429,
    { code: "too_many_requests", retryAfter: 90 },
    "Too many attempts. Please try again in 2 minutes.",
  ],
  [500, { code: "internal_error" }, failed],
  [401, { code: "other" }, failed],
])("explains %i %j above the form, and keeps the session", async (status, error, message) => {
  await refuseWith(status, error);

  const { result, sent } = await send();

  expect(result).toMatchObject({ status });
  expect((result as { data: unknown }).data).toEqual({
    code: error.code,
    message,
    errors: {},
    values: {},
  });
  expect(sent).toEqual([]);
});
