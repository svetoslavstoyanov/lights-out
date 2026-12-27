import { createServer, type RequestListener, type Server } from "node:http";
import type { AddressInfo } from "node:net";
import { text } from "node:stream/consumers";
import { afterEach, expect, it } from "vite-plus/test";
import { createApiClient, getStatus } from "./index.ts";

const report = {
  api: "ok",
  database: "unavailable",
  version: "1.2.3",
  // As .NET writes it.
  checkedAt: "2026-12-24T10:15:30.1234567+00:00",
};

let server: Server | undefined;

afterEach(() => {
  server?.close();
  server?.closeAllConnections();
});

/** Starts an API that answers like this, and returns its address. */
async function answer(listener: RequestListener): Promise<string> {
  const started = createServer(listener);
  server = started;
  await new Promise<void>((done) => started.listen(0, "127.0.0.1", done));
  return `http://127.0.0.1:${(started.address() as AddressInfo).port}`;
}

const answerJson = (body: unknown, status = 200) =>
  answer((_, response) => {
    response.writeHead(status, { "content-type": "application/json" }).end(JSON.stringify(body));
  });

it("gets the status report", async () => {
  const baseUrl = await answerJson(report);

  const { data, error } = await getStatus({ client: createApiClient({ baseUrl, timeout: 1000 }) });

  expect(error).toBeUndefined();
  expect(data).toEqual(report);
});

it("sends each client's own headers, also when both send at the same time", async () => {
  const seen: unknown[] = [];
  const baseUrl = await answer((request, response) => {
    seen.push([request.url, request.headers["x-visitor"], request.headers["x-first"]]);
    response.writeHead(200, { "content-type": "application/json" }).end(JSON.stringify(report));
  });
  const first = createApiClient({
    baseUrl,
    timeout: 1000,
    headers: { "x-visitor": "1", "x-first": "yes" },
  });
  const second = createApiClient({ baseUrl, timeout: 1000, headers: { "x-visitor": "2" } });

  await Promise.all([getStatus({ client: first }), getStatus({ client: second })]);

  expect(first).not.toBe(second);
  expect(seen).toHaveLength(2);
  expect(seen).toContainEqual(["/api/v1/status", "1", "yes"]);
  expect(seen).toContainEqual(["/api/v1/status", "2", undefined]);
});

it.each([
  ["a missing field", { ...report, version: undefined }],
  ["an unknown state", { ...report, database: "broken" }],
  ["a time that is none", { ...report, checkedAt: "yesterday" }],
])("reports an answer with %s as an error", async (_, body) => {
  const baseUrl = await answerJson(body);

  const { data, error } = await getStatus({ client: createApiClient({ baseUrl, timeout: 1000 }) });

  expect(data).toBeUndefined();
  expect(error).toBeDefined();
});

it("reports an answer that is not JSON as an error", async () => {
  const baseUrl = await answer((_, response) => {
    response.writeHead(200, { "content-type": "text/html" }).end("<h1>Hello</h1>");
  });

  const { data, error } = await getStatus({ client: createApiClient({ baseUrl, timeout: 1000 }) });

  expect(data).toBeUndefined();
  expect(error).toBeDefined();
});

it("reports an error status as an error", async () => {
  const baseUrl = await answerJson({ status: 500, code: "internal_error" }, 500);

  const { data, error, response } = await getStatus({
    client: createApiClient({ baseUrl, timeout: 1000 }),
  });

  expect(data).toBeUndefined();
  expect(error).toMatchObject({ code: "internal_error" });
  expect(response?.status).toBe(500);
});

it("reports an API that is not there as an error", async () => {
  // The system never gives this port to a server of another test, unlike one that was just closed.
  const baseUrl = "http://127.0.0.1:2";

  const { data, error } = await getStatus({ client: createApiClient({ baseUrl, timeout: 1000 }) });

  expect(data).toBeUndefined();
  expect(error).toBeInstanceOf(Error);
});

it.each<[string, RequestListener]>([
  ["never answers", () => {}],
  [
    "stops in the middle of its answer",
    (_, response) => {
      response.writeHead(200, { "content-type": "application/json" }).write('{"api":');
    },
  ],
])("gives up after the time limit when the API %s", async (_, listener) => {
  const baseUrl = await answer(listener);
  const start = performance.now();

  const { data, error } = await getStatus({ client: createApiClient({ baseUrl, timeout: 200 }) });

  expect(data).toBeUndefined();
  expect(error).toMatchObject({ name: "TimeoutError" });
  expect(performance.now() - start).toBeLessThan(1000);
});

it("can also be stopped by the caller", async () => {
  const baseUrl = await answer(() => {});

  const { error } = await getStatus({
    client: createApiClient({ baseUrl, timeout: 5000 }),
    signal: AbortSignal.timeout(100),
  });

  expect(error).toBeDefined();
});

it("sends a body", async () => {
  const baseUrl = await answer(async (request, response) => {
    const body = await text(request);
    response.writeHead(200, { "content-type": "application/json" }).end(body);
  });
  const client = createApiClient({ baseUrl, timeout: 1000 });

  const { data } = await client.post({ url: "/echo", body: { name: "value" } });

  expect(data).toEqual({ name: "value" });
});
