import { createServer, type RequestListener, type Server } from "node:http";
import type { AddressInfo } from "node:net";
import { afterEach, expect, it } from "vite-plus/test";
import { createApiClient, getStatus, toResult } from "./index.ts";

const report = {
  api: "ok",
  database: "ok",
  version: "1.2.3",
  checkedAt: "2026-12-24T10:15:30.1234567+00:00",
};
const apiError = {
  status: 500,
  code: "internal_error",
  traceId: "4bf92f3577b34da6a3ce929d0e0e4736",
};
const problem = "application/problem+json";
const serviceUnavailable = { code: "service_unavailable" };

let server: Server | undefined;

afterEach(() => {
  server?.close();
  server?.closeAllConnections();
});

/** Starts an API that answers like this, and returns a client for it. */
async function connect(listener: RequestListener, timeout = 1000) {
  const started = createServer(listener);
  server = started;
  await new Promise<void>((done) => started.listen(0, "127.0.0.1", done));
  const { port } = started.address() as AddressInfo;
  return createApiClient({ baseUrl: `http://127.0.0.1:${port}`, timeout });
}

const connectTo = (status: number, type: string, body: string) =>
  connect((_, response) => {
    response.writeHead(status, { "content-type": type }).end(body);
  });

it("returns the data of a success", async () => {
  const client = await connectTo(200, "application/json", JSON.stringify(report));

  expect(await toResult(getStatus({ client }))).toEqual({ data: report });
});

it.each([
  ["without fields", apiError],
  [
    "with the codes of invalid fields",
    { ...apiError, status: 400, code: "validation_failed", errors: { name: ["too_short"] } },
  ],
  [
    "with the seconds to wait",
    { ...apiError, status: 429, code: "too_many_requests", retryAfter: 60 },
  ],
  ["with a code that is new", { ...apiError, status: 409, code: "name_taken" }],
])("keeps an error of the API %s", async (_, body) => {
  const client = await connectTo(body.status, problem, JSON.stringify(body));

  const { data, error } = await toResult(getStatus({ client }));

  expect(data).toBeUndefined();
  expect(error).toEqual(body);
});

it("reports an API that is not there as unavailable", async () => {
  // The system never gives this port to a server of another test, unlike one that was just closed.
  const client = createApiClient({ baseUrl: "http://127.0.0.1:2", timeout: 1000 });

  const { error, reason } = await toResult(getStatus({ client }));

  expect(error).toEqual(serviceUnavailable);
  expect(reason).toBeInstanceOf(TypeError);
});

// Both for a success and for an error, because the client reads their bodies in different places.
it.each([200, 500])(
  "reports a connection that breaks off inside an answer with status %i as unavailable",
  async (status) => {
    const client = await connect((_, response) => {
      response.writeHead(status, { "content-type": problem });
      response.write('{"api":', () => response.destroy());
    });

    const { error, reason } = await toResult(getStatus({ client }));

    expect(error).toEqual(serviceUnavailable);
    expect(reason).toBeInstanceOf(TypeError);
  },
);

it.each<[string, RequestListener]>([
  ["before an answer", () => {}],
  ["inside a success", (_, response) => void response.writeHead(200).write('{"api":')],
  ["inside an error", (_, response) => void response.writeHead(500).write('{"status":')],
])("reports the end of the time limit %s as unavailable", async (_, listener) => {
  const client = await connect(listener, 200);

  const { error, reason } = await toResult(getStatus({ client }));

  expect(error).toEqual(serviceUnavailable);
  expect(reason).toMatchObject({ name: "TimeoutError" });
});

it.each<[string, number, string, string]>([
  ["a web page", 500, "text/html", "<h1>hidden7f3a</h1>"],
  ["the web page of a proxy", 502, "text/html", "<h1>502 Bad Gateway</h1>"],
  ["nothing", 503, "text/plain", ""],
  ["broken JSON", 500, problem, '{"status":500,'],
  ["JSON that is no object", 500, problem, "null"],
  ["another problem format", 500, problem, '{"title":"hidden7f3a","status":500}'],
  ["a wrong trace ID", 500, problem, JSON.stringify({ ...apiError, traceId: "hidden7f3a" })],
  ["the status of another answer", 502, problem, JSON.stringify(apiError)],
  ["a success that is a web page", 200, "text/html", "<h1>hidden7f3a</h1>"],
  ["a success with a missing field", 200, "application/json", '{"api":"ok"}'],
])("reports %s as unexpected, with the status", async (_, status, type, body) => {
  const client = await connectTo(status, type, body);

  const { data, error } = await toResult(getStatus({ client }));

  expect(data).toBeUndefined();
  expect(error).toEqual({ code: "unexpected_response", status });
});

const withoutContent: [string, number, RequestListener][] = [
  ["status 204", 204, (_, response) => void response.writeHead(204).end()],
  ["length 0", 200, (_, response) => void response.writeHead(200, { "content-length": 0 }).end()],
  [
    "an empty body",
    200,
    (_, response) => void response.writeHead(200).write("", () => response.end()),
  ],
];

it.each(withoutContent)(
  "reports a success with %s as unexpected when the API promises content",
  async (_, status, listener) => {
    const client = await connect(listener);

    const { data, error } = await toResult(getStatus({ client }));

    expect(data).toBeUndefined();
    expect(error).toEqual({ code: "unexpected_response", status });
  },
);

it("accepts a success without content when the API promises none", async () => {
  const client = await connect((_, response) => void response.writeHead(204).end());

  const { error } = await toResult(client.post({ url: "/sign-out" }));

  expect(error).toBeUndefined();
});
