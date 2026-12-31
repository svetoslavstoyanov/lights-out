import { createServer, type Server } from "node:http";
import type { AddressInfo } from "node:net";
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
const cookie = "__Host-session=hidden-key-7f3a";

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
  const started = createServer((request, response) => {
    received.push([request.method, request.url, request.headers.cookie]);
    response.writeHead(status, { "content-type": "application/json", ...headers });
    response.end(body && JSON.stringify(body));
  });
  server = started;
  await new Promise<void>((done) => started.listen(0, "127.0.0.1", done));
  settings.API_INTERNAL_URL = `http://127.0.0.1:${(started.address() as AddressInfo).port}`;
}

const refuseWith = (status: number, code: string) =>
  answer(status, { status, code, traceId: "0".repeat(32) });

function stop() {
  settings.API_INTERNAL_URL = missingApi;
}

async function createEvent(search = "") {
  const url = new URL(`https://example.com/account${search}`);
  const { cookies, readSent } = await createCookies(url, cookie);
  const setHeaders = vi.fn<(headers: Record<string, string>) => void>();
  const event = { url, cookies, setHeaders, getClientAddress: () => "192.0.2.1" };
  return { event: { ...event, locals: createTrace() }, setHeaders, readSent };
}

/** Whatever happens, the key may not be in the page, a redirect or the log. */
const expectNoKey = (result: unknown) =>
  expect(JSON.stringify([result, log.mock.calls])).not.toContain("hidden-");

/** Opens the page, and returns its data or what was thrown. */
async function open(search?: string) {
  const { event, setHeaders } = await createEvent(search);
  const result: unknown = await load(event as unknown as PageServerLoadEvent).catch(
    (thrown: unknown) => thrown,
  );
  expect(setHeaders.mock.calls).toEqual([[{ "cache-control": "no-store" }]]);
  expectNoKey(result);
  return result;
}

/** Sends the form to log out. */
async function logOut() {
  const { event, readSent } = await createEvent();
  const result: unknown = await actions
    .default(event as unknown as RequestEvent)
    .catch((thrown: unknown) => thrown);
  expectNoKey(result);
  return { result, sent: readSent() };
}

it("shows the player's own account", async () => {
  await answer(200, account);

  expect(await open()).toEqual({ account, passwordChanged: false, nameChanged: false });
  expect(received).toEqual([["GET", "/api/v1/account", cookie]]);
});

it.each([
  ["?done=password", true, false],
  ["?done=name", false, true],
  ["?done=other", false, false],
  ["?done=", false, false],
])("knows from %s what was just changed", async (search, passwordChanged, nameChanged) => {
  await answer(200, account);

  expect(await open(search)).toEqual({ account, passwordChanged, nameChanged });
});

it("leads to log in without a valid session", async () => {
  await refuseWith(401, "not_logged_in");

  const result = await open();

  expect(isRedirect(result)).toBe(true);
  // 303 and not 307, which would send the form to log out again to the login page.
  expect(result).toMatchObject({ status: 303, location: "/log-in?next=/account" });
  expect(log).not.toHaveBeenCalled();
});

it("opens the error page of a lost connection when the API cannot be reached", async () => {
  stop();

  const result = await open();

  expect(isHttpError(result, 503)).toBe(true);
  expect(result).toMatchObject({ body: { code: "service_unavailable" } });
  expect(log).toHaveBeenCalledOnce();
});

it("opens the general error page when the API fails", async () => {
  await refuseWith(500, "internal_error");

  const result = await open();

  expect(isHttpError(result, 500)).toBe(true);
  expect(result).not.toHaveProperty("body.code");
  expect(log).toHaveBeenCalledOnce();
});

it("logs out, removes the cookie as the API says and leads to the home page", async () => {
  const removed =
    "__Host-session=; expires=Thu, 01 Jan 1970 00:00:00 GMT; path=/; secure; samesite=lax; httponly";
  await answer(204, undefined, { "set-cookie": removed });

  const { result, sent } = await logOut();

  expect(isRedirect(result)).toBe(true);
  expect(result).toMatchObject({ status: 303, location: "/" });
  expect(sent).toEqual([expect.stringMatching(/^__Host-session=;.* Expires=Thu, 01 Jan 1970/)]);
  expect(received).toEqual([["DELETE", "/api/v1/sessions/current", cookie]]);
});

it("removes the cookie of a session that has already ended, without an error", async () => {
  await refuseWith(401, "not_logged_in");

  const { result, sent } = await logOut();

  expect(isRedirect(result)).toBe(true);
  expect(result).toMatchObject({ status: 303, location: "/" });
  expect(sent).toEqual([expect.stringMatching(/^__Host-session=; Max-Age=0;.*Secure/)]);
});

// The session may still exist, so the player must not believe that it has ended.
it.each([
  ["cannot be reached", stop, 503, "service_unavailable"],
  ["fails", () => refuseWith(500, "internal_error"), 500, "internal_error"],
  // Decided by the code: this one does not say that the session has ended.
  ["refuses for another reason", () => refuseWith(401, "other"), 401, "other"],
])("keeps the cookie and says so when the API %s", async (_, start, status, code) => {
  await start();

  const { result, sent } = await logOut();

  expect(result).toMatchObject({ status });
  expect((result as { data: unknown }).data).toEqual({
    code,
    message: m.account_log_out_failed(),
    errors: {},
    values: {},
  });
  expect(sent).toEqual([]);
});
