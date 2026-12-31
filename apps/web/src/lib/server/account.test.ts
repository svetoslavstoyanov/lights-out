import { createServer, type Server } from "node:http";
import type { AddressInfo } from "node:net";
import { isRedirect } from "@sveltejs/kit";
import { afterEach, expect, it, vi } from "vite-plus/test";
import { loadAccount } from "./account.ts";
import { createTrace } from "./trace.ts";

const settings = vi.hoisted(() => ({ API_INTERNAL_URL: "", WEB_URL: "https://example.com" }));
vi.mock("$app/env/private", () => settings);

let server: Server | undefined;
afterEach(() => {
  server?.close();
  server?.closeAllConnections();
});

/** Starts an API that answers like this. */
async function answer(status: number, body: object): Promise<void> {
  const started = createServer((_, response) => {
    response.writeHead(status, { "content-type": "application/json" });
    response.end(JSON.stringify(body));
  });
  server = started;
  await new Promise<void>((done) => started.listen(0, "127.0.0.1", done));
  settings.API_INTERNAL_URL = `http://127.0.0.1:${(started.address() as AddressInfo).port}`;
}

/** Opens a private page, and returns its account or what was thrown. */
async function open(address: string) {
  const setHeaders = vi.fn<(headers: Record<string, string>) => void>();
  const result: unknown = await loadAccount({
    url: new URL(address, "https://example.com"),
    setHeaders,
    cookies: { get: () => undefined } as never,
    getClientAddress: () => "192.0.2.1",
    locals: createTrace(),
  }).catch((thrown: unknown) => thrown);
  // Also when it leads to another page.
  expect(setHeaders.mock.calls).toEqual([[{ "cache-control": "no-store" }]]);
  return result;
}

// What the page does when the API fails is in the tests of /account.
it("returns the account of the player", async () => {
  const account = { displayName: "Max-1", email: "name@example.com" };
  await answer(200, account);

  expect(await open("/account/delete")).toEqual(account);
});

it.each([
  ["/account", "/log-in?next=/account"],
  ["/account?done=name", "/log-in?next=/account"],
  ["/account/delete", "/log-in?next=/account/delete"],
])("leads from %s without a valid session to %s", async (address, location) => {
  await answer(401, { status: 401, code: "not_logged_in", traceId: "0".repeat(32) });

  const result = await open(address);

  expect(isRedirect(result)).toBe(true);
  expect(result).toMatchObject({ status: 303, location });
});
