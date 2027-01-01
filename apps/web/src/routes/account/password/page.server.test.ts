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

const currentPassword = "a hidden made-up password";
const newPassword = "another hidden password";
const typed = { currentPassword, newPassword };
const cookie = "__Host-session=hidden-session";
const address = "https://example.com/account/password";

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

/** Whatever happens, no password or key may be in the page, a redirect or the log. */
const expectNoSecret = (result: unknown) =>
  expect(JSON.stringify([result, log.mock.calls])).not.toContain("hidden");

/** Sends the form of the page. */
async function send(fields: Record<string, string> = typed) {
  const { event, readSent } = await createEvent(fields);
  const result: unknown = await actions
    .default(event as unknown as RequestEvent)
    .catch((thrown: unknown) => thrown);
  expectNoSecret(result);
  return { result, sent: readSent() };
}

it("leads to log in when the session ended while the form was open", async () => {
  await refuseWith(401, { code: "not_logged_in" });

  const { result, sent } = await send();

  expect(isRedirect(result)).toBe(true);
  expect(result).toMatchObject({ status: 303, location: "/log-in?next=/account/password" });
  expect(sent).toEqual([]);
});

const required = m.error_field_required();
const tooLong = m.error_field_password_too_long();

it.each([
  ["nothing", {}, { currentPassword: [required], newPassword: [required] }],
  [
    "too much",
    { currentPassword: "x".repeat(129), newPassword: "x".repeat(129) },
    { currentPassword: [tooLong], newPassword: [tooLong] },
  ],
  [
    "a short new password",
    { currentPassword, newPassword: "elevenchars" },
    { newPassword: [m.error_field_password_too_short()] },
  ],
  [
    "a new password with other characters",
    { currentPassword, newPassword: "é".repeat(12) },
    { newPassword: [m.error_field_password_invalid_characters()] },
  ],
])("finds wrong fields without the API: %s", async (_, fields, errors) => {
  await answer(204);

  const { result } = await send(fields as Record<string, string>);

  expect(result).toMatchObject({ status: 400 });
  expect((result as { data: unknown }).data).toEqual({
    code: "validation_failed",
    message: m.error_validation_failed(),
    errors,
    values: {},
  });
  expect(received).toEqual([]);
});

it.each([
  ["too_common", m.error_field_too_common()],
  ["required", required],
])("shows what only the API finds wrong with the new password: %s", async (code, message) => {
  await refuseWith(400, { code: "validation_failed", errors: { newPassword: [code] } });

  const { result, sent } = await send();

  expect(result).toMatchObject({ status: 400 });
  expect((result as { data: unknown }).data).toEqual({
    code: "validation_failed",
    message: m.error_validation_failed(),
    errors: { newPassword: [message] },
    values: {},
  });
  expect(sent).toEqual([]);
});

// Anything that is typed as the current password is only right or wrong.
it("shows a wrong current password at its field, with a text of its own", async () => {
  await refuseWith(400, { code: "wrong_password" });

  const { result, sent } = await send({ currentPassword: " ", newPassword });

  expect(result).toMatchObject({ status: 400 });
  expect((result as { data: unknown }).data).toEqual({
    code: "validation_failed",
    message: m.error_validation_failed(),
    errors: {
      currentPassword: ["This is not your current password. Please check it and try again."],
    },
    values: {},
  });
  expect(sent).toEqual([]);
  expect(received).toHaveLength(1);
});

const failed =
  "We could not confirm that your password was changed. Please try again in a moment. If you are then asked to log in, try your new password first.";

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
