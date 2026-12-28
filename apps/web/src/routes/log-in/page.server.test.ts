import { createServer, type Server } from "node:http";
import type { AddressInfo } from "node:net";
import { json } from "node:stream/consumers";
import { isRedirect } from "@sveltejs/kit";
import { afterEach, beforeEach, expect, it, vi } from "vite-plus/test";
import type { RequestEvent } from "./$types";
import { actions, load } from "./+page.server.ts";
import { m } from "#lib/paraglide/messages.js";
import { missingApi } from "#lib/server/test-api.ts";
import { createCookies } from "#lib/server/test-cookies.ts";
import { createTrace } from "#lib/server/trace.ts";

const settings = vi.hoisted(() => ({ API_INTERNAL_URL: "", WEB_URL: "https://example.com" }));
vi.mock("$app/env/private", () => settings);

const key = "hidden-key";
const oldKey = "hidden-old-key-7f3a";
const password = "hidden-password-7f3a";
const details = { email: "name@example.com", password };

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
    received.push([request.url, request.headers.cookie, await json(request)]);
    response.writeHead(status, { "content-type": "application/json", ...headers });
    response.end(body && JSON.stringify(body));
  });
  server = started;
  await new Promise<void>((done) => started.listen(0, "127.0.0.1", done));
  settings.API_INTERNAL_URL = `http://127.0.0.1:${(started.address() as AddressInfo).port}`;
}

const sessionCookie = `__Host-session=${key}; path=/; secure; samesite=lax; httponly`;
const accept = () => answer(204, undefined, { "set-cookie": sessionCookie });
const refuseWith = (status: number, error: object) =>
  answer(status, { status, traceId: "0".repeat(32), ...error });

/** Sends the form of the page. */
async function send(fields: Record<string, string> = details, search = "") {
  const url = new URL(`https://example.com/log-in${search}`);
  const { cookies, readSent } = await createCookies(url, `__Host-session=${oldKey}`);
  const event = {
    url,
    request: new Request(url, { method: "POST", body: new URLSearchParams(fields) }),
    cookies,
    getClientAddress: () => "192.0.2.1",
    locals: createTrace(),
  };
  const result: unknown = await actions
    .default(event as unknown as RequestEvent)
    .catch((thrown: unknown) => thrown);
  // Whatever happens, none of them may be in the page, a redirect or the log.
  expect(JSON.stringify([result, log.mock.calls])).not.toMatch(/hidden-/);
  return { result, sent: readSent() };
}

function open(search: string) {
  const setHeaders = vi.fn<(headers: Record<string, string>) => void>();
  const url = new URL(`https://example.com/log-in${search}`);
  return { data: load({ setHeaders, url } as never), setHeaders };
}

it("keeps the page out of the browser's store", () => {
  expect(open("").setHeaders.mock.calls).toEqual([[{ "cache-control": "no-store" }]]);
});

it.each([
  ["?done=confirmed", true],
  ["", false],
  ["?done=", false],
  ["?done=reset", false],
  ["?done=<script>", false],
])("knows after %j whether the visitor has just confirmed", (search, confirmed) => {
  expect(open(search).data).toMatchObject({ confirmed });
});

it.each([
  ["?done=reset", true],
  ["?done=reset&next=/account", true],
  ["", false],
  ["?done=confirmed", false],
  ["?done=other", false],
])("knows after %j whether the visitor has just set a new password", (search, reset) => {
  expect(open(search).data).toMatchObject({ reset });
});

it.each([
  ["?next=/account", true],
  ["?next=%2Faccount", true],
  ["?done=confirmed&next=/account", true],
  ["?next=/account?done=name", true],
  ["?next=/account/delete", true],
  ["?next=%2Faccount%2Fdelete", true],
  ["", false],
  ["?done=confirmed", false],
  ["?next=", false],
  ["?next=/status", false],
  ["?next=//account", false],
  ["?next=/account-deleted", false],
  ["?next=/account/../status", false],
  ["?next=https://example.net/account/delete", false],
])("knows after %j whether a page of the account needs the login", (search, needed) => {
  expect(open(search).data).toMatchObject({ needed });
});

it("logs in, gives the browser the new session and leads to the account", async () => {
  await accept();

  const { result, sent } = await send();

  expect(isRedirect(result)).toBe(true);
  expect(result).toMatchObject({ status: 303, location: "/account" });
  expect(sent).toHaveLength(1);
  expect(sent[0]).toContain(`__Host-session=${key};`);
  // With the old session, which the API ends.
  expect(received).toEqual([
    ["/api/v1/sessions", `__Host-session=${oldKey}`, { ...details, stayLoggedIn: false }],
  ]);
});

it("tells the API to keep the player logged in when the box is checked", async () => {
  await accept();
  await send({ ...details, stayLoggedIn: "on" });

  expect(received).toEqual([
    [expect.anything(), expect.anything(), { ...details, stayLoggedIn: true }],
  ]);
});

it.each([
  ["?next=%2Fterms%3Fpage%3D2", "/terms?page=2"],
  ["?done=confirmed", "/account"],
  ["?next=https://example.net/", "/"],
  ["?next=//example.net", "/"],
])("leads after logging in at %j to %s", async (search, location) => {
  await accept();

  expect((await send(details, search)).result).toMatchObject({ status: 303, location });
});

it("finds missing and wrong fields without the API", async () => {
  await accept();

  expect((await send({})).result).toMatchObject({
    status: 400,
    data: {
      code: "validation_failed",
      message: m.error_validation_failed(),
      errors: { email: [m.error_field_required()], password: [m.error_field_required()] },
      values: { email: "", stayLoggedIn: false },
    },
  });
  const wrong = { email: "name.example", password: password.repeat(10), stayLoggedIn: "on" };
  expect((await send(wrong)).result).toMatchObject({
    data: {
      errors: {
        email: [m.error_field_invalid_email()],
        password: [m.error_field_password_too_long()],
      },
      values: { email: "name.example", stayLoggedIn: true },
    },
  });
  expect(received).toEqual([]);
});

// The rules for a new password would say something about the right one.
it.each([" ", "é"])("leaves it to the API to refuse the password %j", async (typed) => {
  await refuseWith(401, { code: "invalid_credentials" });

  expect((await send({ ...details, password: typed })).result).toMatchObject({
    status: 401,
    data: { code: "invalid_credentials", errors: {} },
  });
});

it.each([
  [
    401,
    { code: "invalid_credentials" },
    "The email address or password is wrong, or the email address is not confirmed yet. Please check what you typed and try again.",
  ],
  [429, { code: "login_locked", retryAfter: 900 }, m.error_login_locked()],
  [
    429,
    { code: "too_many_requests", retryAfter: 90 },
    "Too many attempts. Please try again in 2 minutes.",
  ],
  [500, { code: "internal_error" }, m.error_internal_error()],
])("explains %i %j, and keeps all but the password", async (status, error, message) => {
  await refuseWith(status, error);

  const { result, sent } = await send({ ...details, stayLoggedIn: "on" });

  expect(result).toMatchObject({ status });
  expect((result as { data: unknown }).data).toEqual({
    code: error.code,
    message,
    errors: {},
    values: { email: details.email, stayLoggedIn: true },
  });
  // The old session still works.
  expect(sent).toEqual([]);
});

it("shows a message above the form when the API cannot be reached", async () => {
  settings.API_INTERNAL_URL = missingApi;

  expect((await send()).result).toMatchObject({
    status: 503,
    data: {
      code: "service_unavailable",
      message: m.error_service_unavailable(),
      values: { email: details.email, stayLoggedIn: false },
    },
  });
});
