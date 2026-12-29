import { createServer, type Server } from "node:http";
import type { AddressInfo } from "node:net";
import { text } from "node:stream/consumers";
import { isHttpError, isRedirect } from "@sveltejs/kit";
import { afterEach, beforeEach, expect, it, vi } from "vite-plus/test";
import type { PageServerLoadEvent, RequestEvent } from "./$types";
import { actions, load } from "./+page.server.ts";
import { m } from "#lib/paraglide/messages.js";
import { missingApi } from "#lib/server/test-api.ts";
import { createCookies } from "#lib/server/test-cookies.ts";
import { createTrace } from "#lib/server/trace.ts";

const settings = vi.hoisted(() => ({ API_INTERNAL_URL: "", WEB_URL: "https://example.com" }));
vi.mock("$app/env/private", () => settings);

const account = { displayName: "Max-1", email: "name@example.com" };
const cookie = "__Host-session=hidden-session";
const address = "https://example.com/account/display-name";
const noStore = [[{ "cache-control": "no-store" }]];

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
async function answer(status: number, body?: object): Promise<void> {
  const started = createServer(async (request, response) => {
    received.push([request.method, request.url, request.headers.cookie, await text(request)]);
    response.writeHead(status, { "content-type": "application/json" });
    response.end(body && JSON.stringify(body));
  });
  server = started;
  await new Promise<void>((done) => started.listen(0, "127.0.0.1", done));
  settings.API_INTERNAL_URL = `http://127.0.0.1:${(started.address() as AddressInfo).port}`;
}

const refuseWith = (status: number, error: object) =>
  answer(status, { status, traceId: "0".repeat(32), ...error });

async function createEvent(init?: RequestInit) {
  const { cookies, readSent } = await createCookies(address, cookie);
  const setHeaders = vi.fn<(headers: Record<string, string>) => void>();
  const event = {
    url: new URL(address),
    request: new Request(address, init),
    cookies,
    setHeaders,
    getClientAddress: () => "192.0.2.1",
    locals: createTrace(),
  };
  return { event, setHeaders, readSent };
}

/** Whatever happens, the key may not be in the page, a redirect or the log. */
const expectNoKey = (result: unknown) =>
  expect(JSON.stringify([result, log.mock.calls])).not.toContain("hidden");

/** Opens the page, and returns its data or what was thrown. */
async function open(init?: RequestInit) {
  const { event, setHeaders } = await createEvent(init);
  const result: unknown = await load(event as unknown as PageServerLoadEvent).catch(
    (thrown: unknown) => thrown,
  );
  expect(setHeaders.mock.calls).toEqual(noStore);
  expectNoKey(result);
  return result;
}

/** Sends the form of the page. */
async function send(fields: Record<string, string> = { displayName: "Max-2" }) {
  const { event } = await createEvent({ method: "POST", body: new URLSearchParams(fields) });
  const result: unknown = await actions
    .default(event as unknown as RequestEvent)
    .catch((thrown: unknown) => thrown);
  expectNoKey(result);
  return result;
}

const expectRefused = (result: unknown, status: number, data: object) => {
  expect(result).toMatchObject({ status });
  expect((result as { data: unknown }).data).toEqual(data);
};

// Without JavaScript, the page is made right after the form was sent.
it.each(["GET", "POST"])("has the current name, and no more of the account: %s", async (method) => {
  await answer(200, account);

  expect(await open({ method })).toEqual({ displayName: "Max-1" });
  expect(received).toEqual([["GET", "/api/v1/account", cookie, ""]]);
});

it("leads to log in without a valid session, and then back", async () => {
  await refuseWith(401, { code: "not_logged_in" });

  const result = await open();

  expect(isRedirect(result)).toBe(true);
  expect(result).toMatchObject({ status: 303, location: "/log-in?next=/account/display-name" });
});

it("opens the error page of a lost connection when the API cannot be reached", async () => {
  settings.API_INTERNAL_URL = missingApi;

  const result = await open();

  expect(isHttpError(result, 503)).toBe(true);
  expect(result).toMatchObject({ body: { code: "service_unavailable" } });
});

// The form has a message then, which neither the error page nor the login page may replace.
it.each([
  ["fails", () => refuseWith(500, { code: "internal_error" })],
  ["knows no session", () => refuseWith(401, { code: "not_logged_in" })],
  ["cannot be reached", () => void (settings.API_INTERNAL_URL = missingApi)],
])("opens without the name after the form was sent when the API %s", async (_, start) => {
  await start();

  expect(await open({ method: "POST" })).toEqual({ displayName: undefined });
});

// Every name counts towards the limit, so the web server leaves the check to the API.
it.each([
  ["a good name", { displayName: "Max-2" }, "Max-2"],
  ["a wrong name, as typed", { displayName: " _é " }, " _é "],
  ["an empty name", { displayName: "" }, ""],
  ["no field", {}, ""],
])("passes on %s and leads to the account", async (_, fields, displayName) => {
  await answer(204);

  const result = await send(fields as Record<string, string>);

  expect(isRedirect(result)).toBe(true);
  expect(result).toMatchObject({ status: 303, location: "/account?done=name" });
  expect(received).toEqual([
    ["POST", "/api/v1/display-name-changes", cookie, JSON.stringify({ displayName })],
  ]);
});

it("leads to log in when the session ended while the form was open", async () => {
  await refuseWith(401, { code: "not_logged_in" });

  const result = await send();

  expect(isRedirect(result)).toBe(true);
  expect(result).toMatchObject({ status: 303, location: "/log-in?next=/account/display-name" });
});

it.each([
  ["", ["required"], [m.error_field_required()]],
  [
    "_é",
    ["too_short", "invalid_characters"],
    [
      m.error_field_display_name_too_short(),
      m.error_field_display_name_invalid_characters(),
    ],
  ],
  ["Max-2", ["taken"], [m.error_field_taken()]],
])("shows at the field why %j was refused, and keeps it", async (displayName, codes, texts) => {
  await refuseWith(400, { code: "validation_failed", errors: { displayName: codes } });

  expectRefused(await send({ displayName }), 400, {
    code: "validation_failed",
    message: m.error_validation_failed(),
    errors: { displayName: texts },
    values: { displayName },
  });
});

const failed =
  "We could not confirm that your display name was changed. Please try again in a moment.";

it.each([
  [
    429,
    { code: "too_many_requests", retryAfter: 90 },
    "Too many attempts. Please try again in 2 minutes.",
  ],
  [429, { code: "too_many_requests" }, m.error_too_many_requests()],
  [500, { code: "internal_error" }, failed],
  [415, { code: "unsupported_media_type" }, failed],
  [401, { code: "other" }, failed],
])("explains %i %j above the form, and keeps the name", async (status, error, message) => {
  await refuseWith(status, error);

  expectRefused(await send(), status, {
    code: error.code,
    message,
    errors: {},
    values: { displayName: "Max-2" },
  });
});

it("says what to try when the API cannot be reached", async () => {
  settings.API_INTERNAL_URL = missingApi;

  expectRefused(await send(), 503, {
    code: "service_unavailable",
    message: failed,
    errors: {},
    values: { displayName: "Max-2" },
  });
});
