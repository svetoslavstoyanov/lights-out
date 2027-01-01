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
const cookie = "__Host-session=hidden-session";
const address = "https://example.com/account/display-name";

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

async function createEvent(fields: Record<string, string>) {
  const { cookies } = await createCookies(address, cookie);
  const event = {
    url: new URL(address),
    request: new Request(address, { method: "POST", body: new URLSearchParams(fields) }),
    cookies,
    getClientAddress: () => "192.0.2.1",
    locals: createTrace(),
  };
  return { event };
}

/** Whatever happens, the key may not be in the page, a redirect or the log. */
const expectNoKey = (result: unknown) =>
  expect(JSON.stringify([result, log.mock.calls])).not.toContain("hidden");

/** Sends the form of the page. */
async function send(fields: Record<string, string> = { displayName: "Max-2" }) {
  const { event } = await createEvent(fields);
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

// Every name counts towards the limit, so the web server leaves the check to the API.
it.each([
  ["a wrong name, as typed", { displayName: " _é " }, " _é "],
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
  [
    "_é",
    ["too_short", "invalid_characters"],
    [m.error_field_display_name_too_short(), m.error_field_display_name_invalid_characters()],
  ],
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
  [500, { code: "internal_error" }, failed],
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
