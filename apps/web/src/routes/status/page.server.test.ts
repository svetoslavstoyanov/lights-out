import { createServer, type RequestListener, type Server } from "node:http";
import type { AddressInfo } from "node:net";
import { missingApi } from "#lib/server/test-api.ts";
import { createTrace } from "#lib/server/trace.ts";
import { afterEach, beforeEach, expect, it, vi } from "vite-plus/test";
import type { PageServerLoadEvent } from "./$types";
import { load } from "./+page.server.ts";

const settings = vi.hoisted(() => ({ API_INTERNAL_URL: "", WEB_URL: "https://example.com" }));
vi.mock("$app/env/private", () => settings);
vi.mock("$app/env/public", () => ({ APP_VERSION: "1.0.0-web" }));

const report = {
  api: "ok",
  database: "ok",
  version: "2.0.0-api",
  // As .NET writes it.
  checkedAt: "2026-12-24T14:32:05.1234567+00:00",
};

let server: Server | undefined;
let log = vi.spyOn(console, "log");
beforeEach(() => {
  log = vi.spyOn(console, "log").mockImplementation(() => {});
});
afterEach(() => {
  vi.restoreAllMocks();
  server?.close();
  server?.closeAllConnections();
});

/** Starts an API that answers like this. */
async function answer(listener: RequestListener): Promise<void> {
  const started = createServer(listener);
  server = started;
  await new Promise<void>((done) => started.listen(0, "127.0.0.1", done));
  settings.API_INTERNAL_URL = `http://127.0.0.1:${(started.address() as AddressInfo).port}`;
}

const answerJson = (body: unknown, status = 200) =>
  answer((_, response) => {
    response.writeHead(status, { "content-type": "application/json" }).end(JSON.stringify(body));
  });

/** What the page gets for one visit, and what the visit writes in the log. */
async function visit() {
  const locals = createTrace();
  const setHeaders = vi.fn();
  const event = { locals, setHeaders, cookies: new Map(), getClientAddress: () => "192.0.2.1" };
  const data = await load(event as unknown as PageServerLoadEvent);
  return { data, locals, setHeaders, lines: log.mock.calls.map(([line]) => JSON.parse(line)) };
}

const unavailable = {
  state: "serviceUnavailable",
  api: "unavailable",
  database: "unknown",
  version: "1.0.0-web",
};

it("shows a report with a working database", async () => {
  await answerJson(report);

  const { data, lines } = await visit();

  expect(data).toEqual({
    state: "working",
    api: "working",
    database: "working",
    version: "2.0.0-api",
    // HTML allows at most three digits after the second.
    lastChecked: { dateTime: "2026-12-24T14:32:05.123Z", value: "Dec 24, 2026, 14:32:05 UTC" },
  });
  expect(lines).toEqual([]);
});

it("shows a report with an unavailable database", async () => {
  await answerJson({ ...report, database: "unavailable" });

  expect((await visit()).data).toMatchObject({
    state: "databaseDown",
    api: "working",
    database: "unavailable",
    version: "2.0.0-api",
    lastChecked: { value: "Dec 24, 2026, 14:32:05 UTC" },
  });
});

it("sends the trace of the request and the visitor's address to the API", async () => {
  const seen: unknown[] = [];
  await answer((request, response) => {
    seen.push(request.headers.traceparent, request.headers["x-forwarded-for"]);
    response.end(JSON.stringify(report));
  });

  const { locals } = await visit();

  expect(seen).toEqual([locals.traceparent, "192.0.2.1"]);
});

it("keeps the browser from storing the answer", async () => {
  await answerJson(report);

  expect((await visit()).setHeaders.mock.calls).toEqual([[{ "cache-control": "no-store" }]]);
});

const failures: [string, RequestListener, object][] = [
  [
    "answers with an error",
    (_, response) => {
      response.writeHead(500).end(JSON.stringify({ code: "hidden7f3a" }));
    },
    { apiStatus: 500, errors: [{ name: "object", stack: [] }] },
  ],
  [
    "answers with something else",
    (_, response) => {
      response.end("<h1>hidden7f3a</h1>");
    },
    { apiStatus: 200, errors: [{ name: "SyntaxError", stack: expect.any(Array) }] },
  ],
  [
    "answers with an incomplete report",
    (_, response) => {
      response.end(JSON.stringify({ ...report, version: undefined }));
    },
    { apiStatus: 200, errors: [{ name: "ZodError", stack: expect.any(Array) }] },
  ],
  [
    "answers with success but no content",
    (_, response) => {
      response.writeHead(204).end();
    },
    { apiStatus: 204, errors: [{ name: "ZodError", stack: expect.any(Array) }] },
  ],
  [
    "answers with success and an empty body",
    (_, response) => {
      response.writeHead(200, { "content-length": "0" }).end();
    },
    { apiStatus: 200, errors: [{ name: "ZodError", stack: expect.any(Array) }] },
  ],
  [
    "closes the connection",
    (request) => {
      request.socket.destroy();
    },
    {
      errors: [
        { name: "TypeError", stack: expect.any(Array) },
        { name: "SocketError", stack: expect.any(Array) },
      ],
    },
  ],
];

it.each(failures)(
  "says that the service is unavailable when the API %s, and logs why",
  async (_, listener, reason) => {
    await answer(listener);

    const { data, locals, lines } = await visit();

    expect(data).toEqual(unavailable);
    // One line without the route, so that it does not count as another request.
    expect(lines).toEqual([{ traceId: locals.traceId, ...reason }]);
    const written = JSON.stringify(lines);
    expect(written).not.toContain("hidden7f3a");
    expect(written).not.toContain(new URL(settings.API_INTERNAL_URL).host);
  },
);

it("says that the service is unavailable when nothing listens at the address of the API", async () => {
  settings.API_INTERNAL_URL = missingApi;

  const { data, lines } = await visit();

  expect(data).toEqual(unavailable);
  expect(lines).toHaveLength(1);
  expect(JSON.stringify(lines)).not.toContain(new URL(settings.API_INTERNAL_URL).host);
});

it.each<[string, RequestListener]>([
  ["never answers", () => {}],
  [
    "stops in the middle of its answer",
    (_, response) => {
      response.writeHead(200).write('{"api":');
    },
  ],
])("gives up after 3 seconds when the API %s", async (_, listener) => {
  await answer(listener);
  // The clock of a signal cannot be faked, so the test makes the limit shorter.
  const createSignal = AbortSignal.timeout.bind(AbortSignal);
  const limit = vi.spyOn(AbortSignal, "timeout").mockImplementation(() => createSignal(100));

  const { data, lines } = await visit();

  expect(limit.mock.calls).toEqual([[3000]]);
  expect(data).toEqual(unavailable);
  expect(lines).toEqual([
    expect.objectContaining({ errors: [expect.objectContaining({ name: "TimeoutError" })] }),
  ]);
});
