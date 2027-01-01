import { createServer, type Server } from "node:http";
import type { AddressInfo } from "node:net";
import { json } from "node:stream/consumers";
import { afterEach, beforeEach, expect, it, vi } from "vite-plus/test";
import type { RequestEvent } from "./$types";
import { actions } from "./+page.server.ts";
import { m } from "#lib/paraglide/messages.js";
import { createTrace } from "#lib/server/trace.ts";

const settings = vi.hoisted(() => ({ API_INTERNAL_URL: "", WEB_URL: "https://example.com" }));
vi.mock("$app/env/private", () => settings);

const token = "made-up-link";
const password = "a new made-up password";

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
    received.push([request.url, await json(request)]);
    response.writeHead(status, { "content-type": "application/json" });
    response.end(body && JSON.stringify(body));
  });
  server = started;
  await new Promise<void>((done) => started.listen(0, "127.0.0.1", done));
  settings.API_INTERNAL_URL = `http://127.0.0.1:${(started.address() as AddressInfo).port}`;
}

const refuseWith = (status: number, error: object) =>
  answer(status, { status, traceId: "0".repeat(32), ...error });

/** Sends the form of the page. */
async function send(typed = password) {
  const url = new URL(`https://example.com/reset-password?token=${token}`);
  const event = {
    url,
    request: new Request(url, {
      method: "POST",
      body: new URLSearchParams({ password: typed }),
    }),
    cookies: { get: () => undefined },
    getClientAddress: () => "192.0.2.1",
    locals: createTrace(),
  };
  const result: unknown = await actions
    .default(event as unknown as RequestEvent)
    .catch((thrown: unknown) => thrown);
  // Whatever happens, neither may be in the page, a redirect or the log.
  const written = JSON.stringify([result, log.mock.calls]);
  if (typed.trim()) expect(written).not.toContain(typed);
  expect(written).not.toContain(token);
  return result;
}

it.each([
  ["", m.error_field_required()],
  ["elevenchars", m.error_field_password_too_short()],
  ["x".repeat(129), m.error_field_password_too_long()],
  ["é".repeat(12), m.error_field_password_invalid_characters()],
])("finds a wrong password without the API: %j", async (typed, text) => {
  await answer(204);

  const result = await send(typed);

  expect(result).toMatchObject({ status: 400 });
  expect((result as { data: unknown }).data).toEqual({
    code: "validation_failed",
    message: m.error_validation_failed(),
    errors: { password: [text] },
    values: {},
  });
  expect(received).toEqual([]);
});

it.each([
  ["too_common", "a common password", m.error_field_too_common()],
  ["required", " ".repeat(12), m.error_field_required()],
])("shows what only the API finds wrong: %s", async (code, typed, text) => {
  await refuseWith(400, { code: "validation_failed", errors: { password: [code] } });

  expect(await send(typed)).toMatchObject({
    status: 400,
    data: { code: "validation_failed", errors: { password: [text] }, values: {} },
  });
  expect(received).toHaveLength(1);
});

it.each(["used", "replaced", "expired", "unknown"])(
  "says after sending that the link is %s, which is not a failed try",
  async (state) => {
    await refuseWith(400, { code: `link_${state}` });

    expect(await send()).toEqual({ link: state });
  },
);

it("shows a message above the form when the API fails after sending", async () => {
  await refuseWith(500, { code: "internal_error" });

  expect(await send()).toMatchObject({
    status: 500,
    data: { code: "internal_error", message: m.error_internal_error(), errors: {}, values: {} },
  });
});
