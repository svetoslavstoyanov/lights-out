import { createServer, type RequestListener, type Server } from "node:http";
import type { AddressInfo } from "node:net";
import { json } from "node:stream/consumers";
import { isHttpError, isRedirect } from "@sveltejs/kit";
import { afterEach, beforeEach, expect, it, vi } from "vite-plus/test";
import type { PageServerLoadEvent, RequestEvent } from "./$types";
import { actions, load } from "./+page.server.ts";
import { m } from "#lib/paraglide/messages.js";
import { createTrace } from "#lib/server/trace.ts";

const settings = vi.hoisted(() => ({ API_INTERNAL_URL: "", WEB_URL: "https://example.com" }));
vi.mock("$app/env/private", () => settings);

const token = "hidden-token-7f3a";
const password = "hidden-password-7f3a";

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
async function answer(status: number, body?: object | RequestListener): Promise<void> {
  const started = createServer(async (request, response) => {
    received.push([request.url, await json(request)]);
    if (typeof body === "function") return body(request, response);
    response.writeHead(status, { "content-type": "application/json" });
    response.end(body && JSON.stringify(body));
  });
  server = started;
  await new Promise<void>((done) => started.listen(0, "127.0.0.1", done));
  settings.API_INTERNAL_URL = `http://127.0.0.1:${(started.address() as AddressInfo).port}`;
}

const refuseWith = (status: number, error: object) =>
  answer(status, { status, traceId: "0".repeat(32), ...error });

function createEvent(address: string, init?: RequestInit) {
  const url = new URL(address, "https://example.com");
  return {
    url,
    request: new Request(url, init),
    setHeaders: vi.fn<(headers: Record<string, string>) => void>(),
    cookies: { get: () => undefined },
    getClientAddress: () => "192.0.2.1",
    locals: createTrace(),
  };
}

const withToken = `/confirm-email?token=${token}`;

/** Opens the page, and returns its data or what was thrown. */
async function open(address = withToken, init?: RequestInit) {
  const event = createEvent(address, init);
  const result: unknown = await load(event as unknown as PageServerLoadEvent).catch(
    (thrown: unknown) => thrown,
  );
  // Whatever happens, the browser must not keep the page.
  expect(event.setHeaders.mock.calls).toEqual([[{ "cache-control": "no-store" }]]);
  return result;
}

/** Sends the form of the page. */
async function send(typed: string | undefined = password, address = withToken) {
  const body = new URLSearchParams({ password: typed });
  const event = createEvent(address, { method: "POST", body });
  const result: unknown = await actions
    .default(event as unknown as RequestEvent)
    .catch((thrown: unknown) => thrown);
  // Whatever happens, neither may be in the page, a redirect or the log.
  const written = JSON.stringify([result, log.mock.calls]);
  expect(written).not.toContain(password);
  expect(written).not.toContain(token);
  return result;
}

const noToken = [
  "/confirm-email",
  "/confirm-email?token=",
  `/confirm-email?token=${"a".repeat(101)}`,
];

it.each(["valid", "used", "replaced", "expired", "unknown"])(
  "opens with the state of the link: %s",
  async (state) => {
    await answer(200, { state });

    expect(await open()).toEqual({ link: state });
    // Only checked and not used, because an email program may open the link by itself.
    expect(received).toEqual([["/api/v1/email-link-checks", { token, purpose: "confirmEmail" }]]);
  },
);

it.each(noToken)("does not ask the API about a missing or too long link", async (address) => {
  await answer(200, { state: "valid" });

  expect(await open(address)).toEqual({ link: "unknown" });
  expect(await send(password, address)).toEqual({ link: "unknown" });
  expect(received).toEqual([]);
});

it("opens the error page of a lost connection when the API cannot be reached", async () => {
  await answer(200);
  await new Promise((done) => server!.close(done));

  const thrown = await open();

  expect(isHttpError(thrown, 503)).toBe(true);
  expect(thrown).toMatchObject({ body: { code: "service_unavailable" } });
  expect(log).toHaveBeenCalledOnce();
});

it("opens the general error page when the API fails, and logs it", async () => {
  await refuseWith(500, { code: "internal_error" });

  const thrown = await open();

  expect(isHttpError(thrown, 500)).toBe(true);
  expect(thrown).not.toHaveProperty("body.code");
  expect(log.mock.calls.map(([line]) => JSON.parse(line as string))).toEqual([
    { traceId: expect.any(String), apiStatus: 500, errors: [{ name: "object", stack: [] }] },
  ]);
});

// Without JavaScript, the page is made right after the form was sent. The answer of the form says
// what is wrong, and an API that is gone by now must not replace it with an error page.
it("does not check the link again after the form was sent", async () => {
  await refuseWith(500, { code: "internal_error" });

  expect(await open(withToken, { method: "POST" })).toEqual({ link: "valid" });
  expect(received).toEqual([]);
});

it("confirms with the token of the address and the password, and leads to log in", async () => {
  await answer(204);

  const result = await send();

  expect(isRedirect(result)).toBe(true);
  expect(result).toMatchObject({ status: 303, location: "/log-in?done=confirmed" });
  expect(received).toEqual([["/api/v1/email-confirmations", { token, password }]]);
});

it.each([
  ["", m.error_field_required()],
  [password.repeat(10), m.error_field_password_too_long()],
])("finds a wrong password field without the API: %j", async (typed, text) => {
  await answer(204);

  expect(await send(typed)).toMatchObject({
    status: 400,
    data: {
      code: "validation_failed",
      message: m.error_validation_failed(),
      errors: { password: [text] },
      values: {},
    },
  });
  expect(received).toEqual([]);
});

it.each([
  [400, { code: "wrong_password" }, m.error_wrong_password()],
  // Not the text for logging in, which offers to reset the password.
  [429, { code: "login_locked", retryAfter: 900 }, m.confirm_email_locked()],
  [
    429,
    { code: "too_many_requests", retryAfter: 90 },
    "Too many attempts. Please try again in 2 minutes.",
  ],
])("explains %i %j with the message alone", async (status, error, message) => {
  await refuseWith(status, error);

  expect(await send()).toMatchObject({
    status,
    data: { code: error.code, message, errors: {}, values: {} },
  });
  expect(log).not.toHaveBeenCalled();
});

it.each(["used", "replaced", "expired", "unknown"])(
  "says after sending that the link is %s, which is not a failed try",
  async (state) => {
    await refuseWith(400, { code: `link_${state}` });

    expect(await send()).toEqual({ link: state });
  },
);

it("shows a message above the form when the API cannot be reached after sending", async () => {
  await answer(204);
  await new Promise((done) => server!.close(done));

  expect(await send()).toMatchObject({
    status: 503,
    data: { code: "service_unavailable", message: m.error_service_unavailable(), errors: {} },
  });
});
