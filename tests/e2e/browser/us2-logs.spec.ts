import { randomUUID } from "node:crypto";
import { setTimeout as sleep } from "node:timers/promises";
import { expect } from "@playwright/test";
import { reserveStacks, startApp, type App } from "../support/app.ts";
import { connectionHeaders } from "../support/connection.ts";
import { port } from "../support/instance.ts";
import { test } from "../support/prepared.ts";

// FR-013, with the logs as plan.md describes them: JSON lines with method, route, status,
// duration and trace ID. The tests run their own copy of the app, to read what it writes.

/** Every text and number anywhere inside a line of the log. Field names are not agreed. */
function values(line: unknown): (string | number)[] {
  if (typeof line === "string" || typeof line === "number") return [line];
  if (line && typeof line === "object") return Object.values(line).flatMap(values);
  return [];
}

function jsonLines(output: string): (string | number)[][] {
  return output.split("\n").flatMap((line) => {
    if (!line.startsWith("{")) return [];
    try {
      return [values(JSON.parse(line))];
    } catch {
      return [];
    }
  });
}

const webRoute = /^\/status$/;
const apiRoute = /^\/?api\/v1\/status$/;

/** The log lines of requests to one route. */
const requests = (output: string, route: RegExp) =>
  jsonLines(output).filter((line) => line.some((one) => route.test(String(one))));

const traceIds = (lines: (string | number)[][]) =>
  new Set(lines.flatMap((line) => String(line).match(/\b[0-9a-f]{32}\b/g) ?? []));

async function withTestApp(clone: string, use: (app: App) => Promise<void>): Promise<void> {
  const stacks = await reserveStacks();
  try {
    const app = await startApp(stacks, clone, "test");
    try {
      await use(app);
    } finally {
      await app.stop();
    }
  } finally {
    stacks.release();
  }
}

/** What the app has written since `from`, once the web server and the API have both logged. */
async function logsSince(app: App, from: number): Promise<string> {
  await expect
    .poll(
      () => {
        const output = app.program.output().slice(from);
        return {
          web: requests(output, webRoute).length > 0,
          api: requests(output, apiRoute).length > 0,
        };
      },
      { message: "a log line of the web server and one of the API", timeout: 15_000 },
    )
    .toEqual({ web: true, api: true });
  // For lines that are still on their way.
  await sleep(1000);
  return app.program.output().slice(from);
}

/** A value that nothing else would write. */
const made = (kind: string) => `qa-${kind}-${randomUUID().slice(0, 8)}`;

const get = async (url: string, init?: RequestInit) => {
  const response = await fetch(url, {
    signal: AbortSignal.timeout(15_000),
    ...init,
    // As a proxy would set it. The web server of the test copy needs it.
    headers: { ...connectionHeaders(), ...init?.headers },
  });
  await response.arrayBuffer();
  return response.status;
};

test("US2 FR-013 one request has the same trace ID in the web and API logs", async ({
  prepared,
}) => {
  test.setTimeout(10 * 60_000);
  await withTestApp(prepared.path, async (app) => {
    const ids: string[] = [];
    for (let visit = 0; visit < 2; visit++) {
      const from = app.program.output().length;
      expect(await get(`${app.url}/status`)).toBe(200);
      const output = await logsSince(app, from);
      const web = requests(output, webRoute);
      const api = requests(output, apiRoute);
      expect(web, "lines of the web server for one request").toHaveLength(1);
      expect(api, "lines of the API for one request").toHaveLength(1);

      for (const [name, [line]] of Object.entries({ web, api })) {
        expect(line, `method in the ${name} log`).toContain("GET");
        expect(line.map(String), `status in the ${name} log`).toContain("200");
        expect(
          line.filter((one) => typeof one === "number" && one !== 200).length,
          `duration in the ${name} log`,
        ).toBeGreaterThan(0);
      }

      const shared = [...traceIds(web)].filter((id) => traceIds(api).has(id));
      expect(shared, `trace ID in both lines:\n${output}`).toHaveLength(1);
      ids.push(shared[0]);
    }
    expect(ids[1], "each request has a trace ID of its own").not.toBe(ids[0]);
  });
});

test("US2 FR-013 a password, token and cookie appear in neither log", async ({ prepared }) => {
  test.setTimeout(10 * 60_000);
  const secrets = {
    password: made("password"),
    token: made("token"),
    cookie: made("cookie"),
  };
  const headers = {
    cookie: `session=${secrets.cookie}`,
    authorization: `Bearer ${secrets.token}`,
  };
  const query = `?password=${secrets.password}&token=${secrets.token}`;

  await withTestApp(prepared.path, async (app) => {
    const from = app.program.output().length;
    // In the address, the headers and the body, to pages and endpoints that exist and do not.
    for (const url of [`${app.url}/status`, `${app.apiUrl}/api/v1/status`]) {
      await get(`${url}${query}`, { headers });
      await get(url, {
        method: "POST",
        headers: { ...headers, origin: app.url },
        body: new URLSearchParams(secrets),
      });
      await get(url, {
        method: "POST",
        headers: { ...headers, origin: app.url, "content-type": "application/json" },
        body: JSON.stringify(secrets),
      });
    }
    await get(`${app.url}/no-such-page${query}`, { headers });
    await get(`${app.apiUrl}/api/v1/no-such-address${query}`, { headers });

    // Without log lines, finding nothing would prove nothing.
    await logsSince(app, from);
    const output = app.program.output();
    for (const [kind, secret] of Object.entries(secrets)) {
      const lines = output.split("\n").filter((line) => line.includes(secret));
      expect.soft(lines, `log lines with the made-up ${kind}`).toEqual([]);
    }
  });
});

test("US3 FR-013 a password and token of a failed reset appear in neither log", async ({
  prepared,
}) => {
  test.setTimeout(10 * 60_000);
  const password = made("password");
  const token = made("token");
  const email = `${made("address")}@test.example`;

  await withTestApp(prepared.path, async (app) => {
    // Its API has nothing listening, so the web server writes down an error.
    const offline = `http://127.0.0.1:${port(prepared.path, "TEST_OFFLINE_WEB_PORT")}`;
    const send = (origin: string, path: string, fields: Record<string, string>) =>
      get(`${origin}${path}`, {
        method: "POST",
        headers: { origin, accept: "text/html" },
        body: new URLSearchParams(fields),
      });
    const reset = `/reset-password?token=${token}`;
    const from = app.program.output().length;

    // Refused by the web server, by the API and for the link, and then not answered at all.
    expect(await send(app.url, reset, { password: "short" })).toBe(400);
    expect(await send(app.url, reset, { password: "1q2w3e4r5t6y" })).toBe(400);
    expect(await send(app.url, reset, { password }), "an unknown link").toBe(200);
    expect(await send(offline, reset, { password })).toBe(503);
    expect(await send(offline, "/forgot-password", { email })).toBe(503);

    // Without log lines, finding nothing would prove nothing.
    expect(await get(`${app.url}/status`)).toBe(200);
    await logsSince(app, from);
    const output = app.program.output();
    for (const [kind, secret] of Object.entries({ password, token, email })) {
      const lines = output.split("\n").filter((line) => line.includes(secret));
      expect.soft(lines, `log lines with the made-up ${kind}`).toEqual([]);
    }
  });
});
