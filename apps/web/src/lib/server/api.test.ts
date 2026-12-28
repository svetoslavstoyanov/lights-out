import { createServer, type IncomingHttpHeaders, type Server } from "node:http";
import type { AddressInfo } from "node:net";
import { getStatus } from "@lights-out/api-client";
import type { RequestEvent } from "@sveltejs/kit";
import { afterAll, beforeAll, beforeEach, expect, it, vi } from "vite-plus/test";
import { createRequestClient } from "./api.ts";
import { createTrace } from "./trace.ts";

const settings = vi.hoisted(() => ({ API_INTERNAL_URL: "", WEB_URL: "" }));
vi.mock("$app/env/private", () => settings);

/** The headers of each request that reached the API. */
let received: IncomingHttpHeaders[] = [];
let server: Server;
beforeAll(async () => {
  server = createServer((request, response) => {
    received.push(request.headers);
    response.end("{}");
  });
  await new Promise<void>((done) => server.listen(0, "127.0.0.1", done));
  settings.API_INTERNAL_URL = `http://127.0.0.1:${(server.address() as AddressInfo).port}`;
});
afterAll(() => {
  server.close();
  server.closeAllConnections();
});
beforeEach(() => {
  received = [];
  settings.WEB_URL = "https://example.com";
});

interface Visitor {
  cookies?: Record<string, string>;
  headers?: Record<string, string>;
  getClientAddress?: () => string;
}

const visit = ({ cookies = {}, headers, getClientAddress = () => "192.0.2.1" }: Visitor = {}) =>
  ({
    // SvelteKit has already decoded the values.
    cookies: { get: (name: string) => cookies[name] },
    getClientAddress,
    locals: createTrace(),
    request: new Request("https://example.com/", { headers }),
  }) as unknown as RequestEvent;

/** What the API receives when a page calls it for this visitor. */
async function send(event: RequestEvent) {
  await getStatus({ client: createRequestClient(event, 3000) });
  expect(received).toHaveLength(1);
  return received[0]!;
}

it("sends the trace and the address of the visitor", async () => {
  const event = visit();

  expect(await send(event)).toMatchObject({
    traceparent: event.locals.traceparent,
    "x-forwarded-for": "192.0.2.1",
  });
});

it("sends nothing else that the browser sent", async () => {
  const headers = {
    "x-forwarded-for": "198.51.100.7",
    forwarded: "for=198.51.100.7",
    authorization: "Bearer hidden7f3a",
    "x-other": "hidden7f3a",
  };
  const sent = await send(visit({ headers, cookies: { PARAGLIDE_LOCALE: "hidden7f3a" } }));

  expect(sent["x-forwarded-for"]).toBe("192.0.2.1");
  expect(Object.keys(sent)).not.toEqual(
    expect.arrayContaining([expect.stringMatching(/^(cookie|forwarded|authorization|x-other)$/)]),
  );
  expect(JSON.stringify(sent)).not.toMatch(/hidden7f3a|198\.51/);
});

it.each([
  ["https://example.com", "__Host-session=secure"],
  ["http://localhost:5173", "session=local"],
])("sends only the session cookie that belongs to %s", async (webUrl, cookie) => {
  settings.WEB_URL = webUrl;
  const cookies = { "__Host-session": "secure", session: "local", PARAGLIDE_LOCALE: "en" };

  expect((await send(visit({ cookies }))).cookie).toBe(cookie);
});

it("keeps a strange value inside its one cookie", async () => {
  const value = "a; session=b, c\r\nX-Forwarded-For: 198.51.100.7 é%";
  const sent = await send(visit({ cookies: { "__Host-session": value } }));

  expect(sent.cookie).toMatch(/^__Host-session=[^;,\s]+$/);
  // As the API reads it.
  expect(decodeURIComponent(sent.cookie!.split("=")[1]!)).toBe(value);
  expect(sent["x-forwarded-for"]).toBe("192.0.2.1");
});

it("never mixes two visitors", async () => {
  const [first, second] = ["first", "second"].map((key, index) =>
    createRequestClient(
      visit({
        cookies: { "__Host-session": key },
        getClientAddress: () => `192.0.2.${index}`,
      }),
      3000,
    ),
  );
  await getStatus({ client: first });
  await getStatus({ client: second });

  expect(received.map((one) => [one.cookie, one["x-forwarded-for"]])).toEqual([
    ["__Host-session=first", "192.0.2.0"],
    ["__Host-session=second", "192.0.2.1"],
  ]);
});

it.each([
  ["::1", "::1"],
  ["2001:db8::1", "2001:db8::1"],
  // A server that listens for both kinds sees IPv4 like this. The API reads it as IPv4.
  ["::ffff:192.0.2.1", "::ffff:192.0.2.1"],
  // The name of a network card means something only on this computer.
  ["fe80::1%eth0", "fe80::1"],
])("sends the address %s as %s", async (address, expected) => {
  const sent = await send(visit({ getClientAddress: () => address }));

  expect(sent["x-forwarded-for"]).toBe(expected);
});

// With a wrong or missing address, the API would count all these visitors as one: the web server.
it.each([undefined, "", "unknown", "192.0.2.1, 198.51.100.7", "192.0.2.1:5000"])(
  "makes no client when the address is %j, and does not repeat it",
  (address) => {
    const event = visit({ getClientAddress: () => address as string });

    expect(() => createRequestClient(event, 3000)).toThrow(
      new Error("The visitor has no usable address. Check ADDRESS_HEADER and XFF_DEPTH."),
    );
  },
);

it("makes no client when the web server cannot tell the address", () => {
  const getClientAddress = vi.fn<() => string>().mockImplementation(() => {
    throw new Error("Address header was specified but is absent from request");
  });

  expect(() => createRequestClient(visit({ getClientAddress }), 3000)).toThrow("absent");
});
