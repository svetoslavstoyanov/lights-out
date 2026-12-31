import { randomUUID } from "node:crypto";
import { setTimeout as sleep } from "node:timers/promises";
import { type Browser, expect, type Page } from "@playwright/test";
import {
  button,
  confirmWith,
  heading,
  logIn,
  logInToAccount,
  main,
  nameField,
  newDetails,
  newName,
  newPassword,
  open,
  passwordField,
  signUpForLink,
} from "../support/accounts.ts";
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

/** A confirmed player who is logged in on this page, and the token of the confirmation link. */
async function signUpAndLogIn(page: Page) {
  const details = newDetails();
  const confirmation = await signUpForLink(page, details);
  await page.goto(confirmation, { waitUntil: "networkidle" });
  await confirmWith(page, details.password);
  await logInToAccount(page, details);
  return { details, token: new URL(confirmation).searchParams.get("token")! };
}

/**
 * Makes accounts and uses all of specs/003 on one of them, with forms that work and forms that
 * fail, also against the web server whose API has nothing listening. Returns what no log may have.
 */
async function useAnAccount(browser: Browser, app: App, offline: string) {
  const visit = async () => {
    const context = await browser.newContext({
      baseURL: app.url,
      extraHTTPHeaders: connectionHeaders(),
    });
    return { context, page: await context.newPage() };
  };
  const taken = await visit();
  const other = await signUpAndLogIn(taken.page);
  await taken.context.close();

  const { context, page } = await visit();
  const { details, token } = await signUpAndLogIn(page);
  const renamed = newName();
  const changed = newPassword();
  const wrong = newPassword();
  const short = made("pw").slice(0, 11);
  const invalid = `${newName().slice(0, 12)} !`;
  // Only the long values are keys. The language cookie, for one, says "en".
  const keys: string[] = [];
  const keepKey = async () => {
    const long = (await context.cookies()).filter(({ value }) => value.length >= 20);
    expect(long, "the session cookie").toHaveLength(1);
    keys.push(long[0].value);
  };
  await keepKey();

  const saveName = async (name: string) => {
    await open(page, "/account/display-name", "Change your display name");
    await nameField(page).fill(name);
    await button(page, "Save new name").click();
  };
  const savePassword = async (current: string, next: string) => {
    await open(page, "/account/password", "Change your password");
    await main(page).getByLabel("Current password", { exact: true }).fill(current);
    await main(page).getByLabel("New password", { exact: true }).fill(next);
    await button(page, "Save new password").click();
  };
  const confirmDeletion = async (password: string) => {
    await open(page, "/account/delete", "Delete your account");
    await passwordField(page).fill(password);
    await button(page, "Delete my account").click();
  };
  const toShow = (message: string) => expect(main(page)).toContainText(message);

  await saveName(other.details.displayName);
  await toShow("This display name is already taken.");
  await saveName(invalid);
  await toShow("Please use only the letters");
  for (const name of [renamed, renamed.toUpperCase()]) {
    await saveName(name);
    await expect(page).toHaveURL(/\/account\?done=name$/);
  }

  await savePassword(wrong, changed);
  await toShow("This is not your current password.");
  await savePassword(details.password, short);
  await toShow("Please use at least 12 characters.");
  await savePassword(details.password, changed);
  await expect(page).toHaveURL(/\/account\?done=password$/);
  await keepKey();

  // What the web server writes down when it cannot reach the API.
  const unanswered = async (path: string, form: Record<string, string>) => {
    const response = await page.request.post(`${offline}${path}`, {
      form,
      headers: { origin: offline, accept: "text/html" },
    });
    expect(response.status(), `status of ${path} without the API`).toBe(503);
  };
  await unanswered("/account/display-name", { displayName: renamed });
  await unanswered("/account/password", { currentPassword: changed, newPassword: wrong });
  await unanswered("/account/delete", { password: changed });
  await unanswered("/log-in", { email: details.email, password: changed });

  await confirmDeletion(wrong);
  await toShow("This is not your password.");
  await confirmDeletion(changed);
  await expect(heading(page)).toHaveText("Your account was deleted");

  await open(page, "/log-in", "Log in");
  await logIn(page, { email: details.email, password: changed });
  await toShow("The email address or password is wrong");
  await context.close();

  return {
    "email address": details.email,
    "email address as sent in a form": encodeURIComponent(details.email),
    "old display name": details.displayName,
    "new display name": renamed,
    "invalid display name": invalid,
    "name of the other player": other.details.displayName,
    "first password": details.password,
    "new password": changed,
    "wrong password": wrong,
    "short password": short,
    "token of the confirmation link": token,
    "first session key": keys[0],
    "session key after the password change": keys[1],
  };
}

/** The lines of the web server, which has its routes with a slash in front, as objects. */
const webLines = (output: string): Record<string, unknown>[] =>
  output.split("\n").flatMap((line) => {
    if (!line.startsWith("{")) return [];
    try {
      return [JSON.parse(line)];
    } catch {
      return [];
    }
  });

test("US3 FR-013 and 003 SC-002 no password, token, address or name appears in either log", async ({
  browser,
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

    // specs/003: the whole life of an account. The test copy has a mailbox of its own.
    const mail = /emails at (http:\/\/\S+)/.exec(app.program.output())?.[1];
    expect(mail, "the address of the mailbox of the test copy").toBeDefined();
    const before = process.env.TEST_MAIL_URL;
    process.env.TEST_MAIL_URL = mail;
    let account: Record<string, string>;
    try {
      account = await useAnAccount(browser, app, offline);
    } finally {
      process.env.TEST_MAIL_URL = before;
    }

    // Without log lines, finding nothing would prove nothing.
    expect(await get(`${app.url}/status`)).toBe(200);
    await logsSince(app, from);
    const output = app.program.output();

    // The same output has the lines of the requests above, those of the web server among them.
    const lines = webLines(output);
    for (const route of ["/account/display-name", "/account/password", "/account/delete"]) {
      const done = lines.filter(
        // 200 for a form that the page sends with JavaScript.
        (line) => line.route === route && line.method === "POST" && line.status === 200,
      );
      expect(done.length, `lines of the web server for a form of ${route}`).toBeGreaterThan(0);
      expect(done[0].traceId, `trace ID in the line of ${route}`).toMatch(/^[0-9a-f]{32}$/);
    }
    expect(
      lines.filter((line) => "errors" in line && "traceId" in line).length,
      "error lines of the web server without the API",
    ).toBeGreaterThan(0);

    // Names and addresses are also stored in upper case.
    const lower = output.toLowerCase().split("\n");
    for (const [kind, secret] of Object.entries({ password, token, email, ...account })) {
      const found = lower.filter((line) => line.includes(secret.toLowerCase()));
      expect.soft(found, `log lines with the made-up ${kind}`).toEqual([]);
    }
  });
});
