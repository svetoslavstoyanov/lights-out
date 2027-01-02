import { createServer, type IncomingMessage, type RequestListener, type Server } from "node:http";
import type { AddressInfo } from "node:net";
import { afterEach, beforeEach, expect, it, vi } from "vite-plus/test";
import { createCookies } from "#lib/server/test-cookies.ts";
import { createTrace } from "#lib/server/trace.ts";
import { missingApi } from "#lib/server/test-api.ts";
import type { RequestEvent } from "./$types";
import { GET } from "./+server.ts";

const settings = vi.hoisted(() => ({ API_INTERNAL_URL: "", WEB_URL: "http://localhost:3000" }));
vi.mock("$app/env/private", () => settings);

let server: Server | undefined;
let log = vi.spyOn(console, "log");
let asked: IncomingMessage[] = [];
beforeEach(() => {
  log = vi.spyOn(console, "log").mockImplementation(() => {});
  settings.API_INTERNAL_URL = missingApi;
  asked = [];
});
afterEach(() => {
  vi.restoreAllMocks();
  server?.close();
  server?.closeAllConnections();
});

/** Starts an API that answers like this. */
async function answer(listener: RequestListener): Promise<void> {
  const started = createServer((request, response) => {
    asked.push(request);
    listener(request, response);
  });
  server = started;
  await new Promise<void>((done) => started.listen(0, "127.0.0.1", done));
  settings.API_INTERNAL_URL = `http://127.0.0.1:${(started.address() as AddressInfo).port}`;
}

const answerJson = (body: unknown, status = 200) =>
  answer((_, response) => {
    response.writeHead(status, { "content-type": "application/json" }).end(JSON.stringify(body));
  });

/** One request of the browser, with this cookie header. */
async function ask(cookie = "") {
  const { cookies, readSent } = await createCookies("http://localhost:3000/session", cookie);
  const locals = createTrace();
  const event = { cookies, locals, getClientAddress: () => "192.0.2.1" };
  const response = await GET(event as unknown as RequestEvent);
  return { response, sent: readSent() };
}

it("says false without a session cookie and does not ask the API", async () => {
  const { response, sent } = await ask("other=1");

  expect(response.status).toBe(200);
  expect(response.headers.get("cache-control")).toBe("no-store");
  expect(await response.json()).toEqual({ loggedIn: false });
  expect(sent).toEqual([]);
  expect(log).not.toHaveBeenCalled();
});

it.each([true, false])(
  "asks the API with the session cookie only and passes %s on",
  async (loggedIn) => {
    await answerJson({ loggedIn });

    const { response, sent } = await ask("session=the-key; other=1");

    expect(asked.map(({ url, headers }) => [url, headers.cookie])).toEqual([
      ["/api/v1/sessions/current", "session=the-key"],
    ]);
    expect(response.status).toBe(200);
    expect(response.headers.get("cache-control")).toBe("no-store");
    expect(await response.json()).toEqual({ loggedIn });
    expect(sent).toEqual([]);
  },
);

it.each<[string, RequestListener]>([
  [
    "answers with an error",
    (_, response) => void response.writeHead(500).end(JSON.stringify({ code: "internal_error" })),
  ],
  ["answers with something else", (_, response) => void response.end('{"loggedIn":"yes"}')],
  ["closes the connection", (request) => void request.socket.destroy()],
])("answers 503 without content when the API %s", async (_, listener) => {
  await answer(listener);

  const { response, sent } = await ask("session=the-key");

  expect(response.status).toBe(503);
  expect(await response.text()).toBe("");
  expect(response.headers.get("cache-control")).toBe("no-store");
  expect(sent).toEqual([]);
  expect(log).toHaveBeenCalledOnce();
});

it("gives up after 3 seconds when the API never answers", async () => {
  await answer(() => {});
  // The clock of a signal cannot be faked, so the test makes the limit shorter.
  const createSignal = AbortSignal.timeout.bind(AbortSignal);
  const limit = vi.spyOn(AbortSignal, "timeout").mockImplementation(() => createSignal(100));

  const { response } = await ask("session=the-key");

  expect(limit.mock.calls).toEqual([[3000]]);
  expect(response.status).toBe(503);
});
