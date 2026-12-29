import { once } from "node:events";
import { createServer } from "node:http";
import type { AddressInfo } from "node:net";
import type { Browser, Page, Response } from "@playwright/test";
import {
  button,
  confirmWith,
  createAccount,
  emailField,
  fillSignUp,
  heading,
  main,
  newDetails,
  newName,
  newPassword,
  open,
  passwordField,
  signUpForLink,
  text,
} from "../support/accounts.ts";
import { translations } from "../support/checks.ts";
import { expect, test } from "../support/connection.ts";
import { linkTo, waitForEmails } from "../support/mail.ts";
import { openStatus, productName, refreshButton } from "../support/status.ts";

// The browser protection of specs/002-accounts: FR-019 and SC-007, with the values of "Headers of
// every page" in contracts/web.md.

/** A text of the message files, by its key. */
const fromMessages = (key: string): string => translations("en")[key] ?? `${key} is not in en.json`;

const unknownPath = "/this-page-does-not-exist";

// Every type of page, with its status. A story that adds a page adds one line here.
const pages: [path: string, status: number][] = [
  ["/", 200],
  ["/status", 200],
  [unknownPath, 404],
  ["/sign-up", 200],
  ["/sign-up/sent", 200],
  ["/confirm-email", 200],
  ["/confirm-email/new", 200],
  ["/log-in", 200],
  ["/log-in?done=confirmed", 200],
  ["/log-in?next=/account", 200],
  // Without a session, this ends on the login page. The account page itself is below.
  ["/account", 200],
  ["/forgot-password", 200],
  // Without a token, this is the page of a link that does not work. The form is below.
  ["/reset-password", 200],
  ["/log-in?done=reset", 200],
  ["/terms", 200],
  ["/privacy", 200],
  // Without a session, this ends on the login page. The deletion page itself is below.
  ["/account/delete", 200],
  ["/account-deleted", 200],
  // Without a session, this ends on the login page. The password page itself is below.
  ["/account/password", 200],
  // Without a session, this ends on the login page. The name page itself is below.
  ["/account/display-name", 200],
];

// ---------------------------------------------------------------------------------------------
// The headers

const otherHeaders = {
  "x-content-type-options": "nosniff",
  "referrer-policy": "same-origin",
  "permissions-policy":
    "camera=(), microphone=(), geolocation=(), payment=(), usb=(), serial=(), bluetooth=(), hid=(), midi=(), display-capture=()",
};

/** The policy of a page. `nonce` stands for the random value, which differs each time. */
const pagePolicy = {
  "default-src": "'self'",
  "connect-src": "'self'",
  "font-src": "'self'",
  "form-action": "'self'",
  "style-src": "'self'",
  "script-src": "'nonce' 'self'",
  "style-src-attr": "'unsafe-inline'",
  "img-src": "'self' data:",
  "object-src": "'none'",
  "base-uri": "'none'",
  "frame-ancestors": "'none'",
};

const nonceSource = /'nonce-([A-Za-z0-9+/_=-]+)'/;

/** Each part of a policy with its sources in a fixed order, as neither order means anything. */
function parts(policy: string): Record<string, string> {
  return Object.fromEntries(
    policy
      .split(";")
      .map((part) => part.trim().split(/\s+/))
      .filter(([name]) => name)
      .map(([name, ...sources]) => [
        name,
        sources
          .map((source) => source.replace(nonceSource, "'nonce'"))
          .toSorted()
          .join(" "),
      ]),
  );
}

interface Answer {
  headersArray(): { name: string; value: string }[] | Promise<{ name: string; value: string }[]>;
}

/** Every value of one header, so that a header which was sent twice shows. */
async function headerValues(answer: Answer, name: string): Promise<string[]> {
  return (await answer.headersArray())
    .filter((header) => header.name.toLowerCase() === name)
    .map((header) => header.value);
}

async function expectProtectionHeaders(
  answer: Answer,
  policy: Record<string, string> = pagePolicy,
) {
  const policies = await headerValues(answer, "content-security-policy");
  expect.soft(policies.map(parts), "Content-Security-Policy, sent once").toEqual([policy]);
  for (const [name, value] of Object.entries(otherHeaders)) {
    expect.soft(await headerValues(answer, name), name).toEqual([value]);
  }
  // The tests use an address without HTTPS. Unit tests cover the other case.
  expect
    .soft(await headerValues(answer, "strict-transport-security"), "Strict-Transport-Security")
    .toEqual([]);
}

/** A real unexpected error: the web server fails on a visitor without a usable address. */
async function openUnexpectedError(page: Page): Promise<Response> {
  await page.setExtraHTTPHeaders({ "X-Forwarded-For": "not-an-address" });
  const response = (await page.goto("/status"))!;
  expect(response.status(), "status of the unexpected error").toBe(500);
  return response;
}

for (const [path, status] of pages) {
  test(`FR-019 ${path} has every protection header`, async ({ page }) => {
    const response = (await page.goto(path))!;
    expect(response.status()).toBe(status);
    await expectProtectionHeaders(response);
  });
}

test("FR-019 the page of an unexpected error has every protection header", async ({ page }) => {
  await expectProtectionHeaders(await openUnexpectedError(page));
});

test("FR-019 the page of a refused form has every protection header", async ({
  request,
  baseURL,
}) => {
  // The status page takes no form, so this is an error page without any code made for tests.
  // `accept` as a browser sends it with a form. Without it, the answer is data and not a page.
  const headers = { origin: baseURL!, accept: "text/html" };
  const response = await request.post("/status", { headers, form: {} });
  expect(response.status()).toBe(405);
  expect(response.headers()["content-type"]).toContain("text/html");
  await expectProtectionHeaders(response);
});

test("FR-019 each page gets a new nonce", async ({ page }) => {
  const nonces: string[] = [];
  for (const path of ["/status", "/status", "/", unknownPath]) {
    const response = (await page.goto(path))!;
    const policy = (await response.headerValue("content-security-policy")) ?? "";
    const nonce = policy.match(nonceSource)?.[1];
    expect(nonce, `a nonce in the policy of ${path}`).toBeDefined();
    // 128 bits, as the standard asks, are 22 characters or more.
    expect(nonce!.length, "length of the nonce").toBeGreaterThanOrEqual(22);
    nonces.push(nonce!);
  }
  expect(new Set(nonces).size, `different nonces in ${nonces.join(", ")}`).toBe(nonces.length);
});

// ---------------------------------------------------------------------------------------------
// The pages that need a sign-up

/** What a redirect of our own code gets, as it has no policy of SvelteKit. */
const redirectPolicy = {
  "default-src": "'none'",
  "style-src": "'unsafe-inline'",
  "base-uri": "'none'",
  "form-action": "'none'",
  "frame-ancestors": "'none'",
};

test.describe("without JavaScript, so that the browser gets the redirect itself", () => {
  test.use({ javaScriptEnabled: false });

  test("FR-019 the redirect after signing up has every protection header", async ({ page }) => {
    await open(page, "/sign-up", text.signUpTitle);
    await fillSignUp(page, newDetails());
    const [response] = await Promise.all([
      page.waitForResponse((one) => one.request().method() === "POST"),
      button(page, text.signUp).click(),
    ]);

    expect(response.status(), "a redirect after the form").toBe(303);
    expect(new URL((await response.headerValue("location"))!, response.url()).pathname).toBe(
      "/sign-up/sent",
    );
    await expectProtectionHeaders(response, redirectPolicy);
  });
});

test("FR-019 SC-007 the confirmation form of a real link is protected and blocks nothing", async ({
  page,
}) => {
  const link = await signUpForLink(page, newDetails());
  const blocked = await watchBlockedContent(page);

  const response = (await page.goto(link))!;
  await expectProtectionHeaders(response);
  await settle(page);
  expect(blocked).toEqual([]);
});

test("SC-007 signing up and confirming with JavaScript blocks nothing", async ({ page }) => {
  const blocked = await watchBlockedContent(page);
  await expectPolicy(await open(page, "/sign-up", text.signUpTitle));
  const details = newDetails();
  await fillSignUp(page, details);
  await button(page, text.showPassword).click();
  // Refused by the checks in the browser first, then sent.
  await emailField(page).fill("name.example");
  await button(page, text.signUp).click();
  await expect(emailField(page)).toBeFocused();
  await emailField(page).fill(details.email);
  await button(page, text.signUp).click();
  await expect(heading(page)).toHaveText(text.checkEmailTitle);
  await settle(page);

  const [email] = await waitForEmails(details.email);
  await open(page, linkTo(email, "/confirm-email"), text.confirmTitle);
  await confirmWith(page, details.password);
  await expect(heading(page)).toHaveText(text.logInTitle);
  await settle(page);
  expect(blocked).toEqual([]);
});

// ---------------------------------------------------------------------------------------------
// The pages that need a login

/** Sends the login form of the page that is open, and returns the answer to it. */
async function logInFrom(page: Page, email: string, password: string): Promise<Response> {
  await emailField(page).fill(email);
  await passwordField(page).fill(password);
  const [response] = await Promise.all([
    page.waitForResponse((one) => one.request().method() === "POST"),
    button(page, "Log in").click(),
  ]);
  return response;
}

test("FR-019 SC-007 the account page is protected and blocks nothing", async ({
  page,
  browser,
}) => {
  const account = await createAccount(browser);
  await open(page, "/log-in", text.logInTitle);
  await logInFrom(page, account.email, account.password);
  await expect(heading(page)).toHaveText("Your account");
  const blocked = await watchBlockedContent(page);

  const response = await open(page, "/account", "Your account");
  await expectProtectionHeaders(response);
  await settle(page);
  expect(blocked).toEqual([]);
});

test("SC-007 logging in and out with JavaScript blocks nothing", async ({ page, browser }) => {
  const account = await createAccount(browser);
  const blocked = await watchBlockedContent(page);
  await expectPolicy((await page.goto("/account", { waitUntil: "networkidle" }))!);
  await logInFrom(page, account.email, account.password);
  await expect(heading(page)).toHaveText("Your account");
  await settle(page);
  await button(page, "Log out").click();
  await expect.poll(() => new URL(page.url()).pathname).toBe("/");
  await settle(page);
  expect(blocked).toEqual([]);
});

test.describe("without JavaScript, the redirects of logging in and out", () => {
  test.use({ javaScriptEnabled: false });

  test("FR-019 have every protection header", async ({ page, browser }) => {
    const account = await createAccount(browser);
    const shown = (await page.goto("/account"))!;
    const toLogIn = await shown.request().redirectedFrom()?.response();
    expect(toLogIn, "a redirect from the account page").toBeTruthy();
    await expectProtectionHeaders(toLogIn!, redirectPolicy);

    const loggedIn = await logInFrom(page, account.email, account.password);
    expect(loggedIn.status()).toBe(303);
    await expectProtectionHeaders(loggedIn, redirectPolicy);
    await expect(heading(page)).toHaveText("Your account");

    const [loggedOut] = await Promise.all([
      page.waitForResponse((one) => one.request().method() === "POST"),
      button(page, "Log out").click(),
    ]);
    expect(loggedOut.status()).toBe(303);
    await expectProtectionHeaders(loggedOut, redirectPolicy);
  });
});

// ---------------------------------------------------------------------------------------------
// The deletion of an account (specs/003-profile-account-deletion, FR-013)

/** A new player who is logged in and has the deletion page open, and its answer. */
async function openDeletion(page: Page, browser: Browser) {
  const account = await createAccount(browser);
  await open(page, "/log-in", text.logInTitle);
  await logInFrom(page, account.email, account.password);
  await expect(heading(page)).toHaveText("Your account");
  const response = await open(page, "/account/delete", "Delete your account");
  return { account, response };
}

/** Fills in and sends the deletion form, and returns the answer to it. */
async function deleteFrom(page: Page, password: string): Promise<Response> {
  await passwordField(page).fill(password);
  const [response] = await Promise.all([
    page.waitForResponse((one) => one.request().method() === "POST"),
    button(page, "Delete my account").click(),
  ]);
  return response;
}

test("FR-013 the deletion page of a logged-in player is protected and blocks nothing", async ({
  page,
  browser,
}) => {
  await openDeletion(page, browser);
  const blocked = await watchBlockedContent(page);

  const response = await open(page, "/account/delete", "Delete your account");
  await expectProtectionHeaders(response);
  await settle(page);
  expect(blocked).toEqual([]);
});

test("FR-013 deleting an account with JavaScript blocks nothing", async ({ page, browser }) => {
  const blocked = await watchBlockedContent(page);
  const { account, response } = await openDeletion(page, browser);
  await expectPolicy(response);
  await button(page, text.showPassword).click();
  await deleteFrom(page, account.password);
  await expect(heading(page)).toHaveText("Your account was deleted");
  await settle(page);
  expect(blocked).toEqual([]);
});

test.describe("without JavaScript, the redirect after a deletion", () => {
  test.use({ javaScriptEnabled: false });

  test("FR-013 has every protection header", async ({ page, browser }) => {
    const { account } = await openDeletion(page, browser);
    const response = await deleteFrom(page, account.password);

    expect(response.status(), "a redirect after the form").toBe(303);
    await expectProtectionHeaders(response, redirectPolicy);
    await expect(heading(page)).toHaveText("Your account was deleted");
  });
});

// ---------------------------------------------------------------------------------------------
// The change of a password (specs/003-profile-account-deletion, FR-013)

/** A new player who is logged in and has the password page open, and its answer. */
async function openPasswordChange(page: Page, browser: Browser) {
  const account = await createAccount(browser);
  await open(page, "/log-in", text.logInTitle);
  await logInFrom(page, account.email, account.password);
  await expect(heading(page)).toHaveText("Your account");
  const response = await open(page, "/account/password", "Change your password");
  return { account, response };
}

/** Fills in and sends the password form, and returns the answer to it. */
async function changeFrom(page: Page, current: string): Promise<Response> {
  await main(page).getByLabel("Current password", { exact: true }).fill(current);
  await main(page).getByLabel("New password", { exact: true }).fill(newPassword());
  const [response] = await Promise.all([
    page.waitForResponse((one) => one.request().method() === "POST"),
    button(page, "Save new password").click(),
  ]);
  return response;
}

test("FR-013 the password page is protected, and a change with JavaScript blocks nothing", async ({
  page,
  browser,
}) => {
  const blocked = await watchBlockedContent(page);
  const { account, response } = await openPasswordChange(page, browser);
  await expectProtectionHeaders(response);
  await button(page, "Show current password").click();
  await changeFrom(page, account.password);
  await expect(main(page)).toContainText("Your password was changed.");
  await settle(page);
  expect(blocked).toEqual([]);
});

test.describe("without JavaScript, the redirect after a password change", () => {
  test.use({ javaScriptEnabled: false });

  test("FR-013 has every protection header", async ({ page, browser }) => {
    const { account } = await openPasswordChange(page, browser);
    const response = await changeFrom(page, account.password);

    expect(response.status(), "a redirect after the form").toBe(303);
    await expectProtectionHeaders(response, redirectPolicy);
    await expect(main(page)).toContainText("Your password was changed.");
  });
});

// ---------------------------------------------------------------------------------------------
// The change of a display name (specs/003-profile-account-deletion, FR-013)

/** A new player who is logged in and has the name page open, and its answer. */
async function openNameChange(page: Page, browser: Browser) {
  const account = await createAccount(browser);
  await open(page, "/log-in", text.logInTitle);
  await logInFrom(page, account.email, account.password);
  await expect(heading(page)).toHaveText("Your account");
  const response = await open(page, "/account/display-name", "Change your display name");
  return { account, response };
}

/** Fills in and sends the name form, and returns the answer to it. */
async function renameFrom(page: Page): Promise<Response> {
  await main(page).getByLabel("Display name", { exact: true }).fill(newName());
  const [response] = await Promise.all([
    page.waitForResponse((one) => one.request().method() === "POST"),
    button(page, "Save new name").click(),
  ]);
  return response;
}

test("FR-013 the name page is protected, and a change with JavaScript blocks nothing", async ({
  page,
  browser,
}) => {
  const blocked = await watchBlockedContent(page);
  const { response } = await openNameChange(page, browser);
  await expectProtectionHeaders(response);
  await renameFrom(page);
  await expect(main(page)).toContainText("Your display name was saved.");
  await settle(page);
  expect(blocked).toEqual([]);
});

test.describe("without JavaScript, the redirect after a name change", () => {
  test.use({ javaScriptEnabled: false });

  test("FR-013 has every protection header", async ({ page, browser }) => {
    await openNameChange(page, browser);
    const response = await renameFrom(page);

    expect(response.status(), "a redirect after the form").toBe(303);
    await expectProtectionHeaders(response, redirectPolicy);
    await expect(main(page)).toContainText("Your display name was saved.");
  });
});

// ---------------------------------------------------------------------------------------------
// The pages of a password reset

/** A confirmed account that asks for a reset, and the link of the email. */
async function resetLink(page: Page, browser: Browser): Promise<string> {
  const account = await createAccount(browser);
  await open(page, "/forgot-password", fromMessages("forgot_password_title"));
  await emailField(page).fill(account.email);
  await button(page, fromMessages("forgot_password_submit")).click();
  await expect(main(page).getByText(fromMessages("forgot_password_sent"))).toBeVisible();
  // The confirmation email of the sign-up, and this one.
  const [email] = await waitForEmails(account.email, 2);
  return linkTo(email, "/reset-password");
}

/** Fills in and sends the form of a reset link, and returns the answer to it. */
async function saveNewPassword(page: Page): Promise<Response> {
  await main(page)
    .getByLabel(fromMessages("reset_password_new"), { exact: true })
    .fill(newPassword());
  const [response] = await Promise.all([
    page.waitForResponse((one) => one.request().method() === "POST"),
    button(page, fromMessages("reset_password_submit")).click(),
  ]);
  return response;
}

test("FR-019 SC-007 the form of a real reset link is protected and blocks nothing", async ({
  page,
  browser,
}) => {
  const link = await resetLink(page, browser);
  const blocked = await watchBlockedContent(page);

  const response = await open(page, link, fromMessages("reset_password_title"));
  await expectProtectionHeaders(response);
  await settle(page);
  expect(blocked).toEqual([]);
});

test("SC-007 resetting a password with JavaScript blocks nothing", async ({ page, browser }) => {
  const blocked = await watchBlockedContent(page);
  await expectPolicy((await page.goto("/forgot-password", { waitUntil: "networkidle" }))!);
  const link = await resetLink(page, browser);
  await settle(page);
  await open(page, link, fromMessages("reset_password_title"));
  await button(page, text.showPassword).click();
  await saveNewPassword(page);
  await expect(heading(page)).toHaveText(text.logInTitle);
  await settle(page);
  expect(blocked).toEqual([]);
});

test.describe("without JavaScript, the redirect after a reset", () => {
  test.use({ javaScriptEnabled: false });

  test("FR-019 has every protection header", async ({ page, browser }) => {
    await open(page, await resetLink(page, browser), fromMessages("reset_password_title"));
    const response = await saveNewPassword(page);

    expect(response.status(), "a redirect after the form").toBe(303);
    await expectProtectionHeaders(response, redirectPolicy);
    await expect(heading(page)).toHaveText(text.logInTitle);
  });
});

// ---------------------------------------------------------------------------------------------
// Another website

/** A website of someone else, served by this test. It has another address and another name. */
async function withOtherWebsite(use: (url: string) => Promise<void>): Promise<void> {
  const server = createServer((request, response) => {
    const { searchParams } = new URL(request.url!, "http://localhost");
    response.setHeader("content-type", "text/html");
    const src = searchParams.get("src")!.replaceAll("&", "&amp;").replaceAll('"', "&quot;");
    response.end(`<!doctype html><title>Another website</title><iframe src="${src}"></iframe>`);
  });
  await once(server.listen(0, "127.0.0.1"), "listening");
  try {
    await use(`http://localhost:${(server.address() as AddressInfo).port}`);
  } finally {
    server.closeAllConnections();
    server.close();
  }
}

/** Answers `url` as the app does, with `change` made to the answer on its way to the browser. */
async function rewrite(
  page: Page,
  url: string,
  change: { body?: (body: string) => string; withoutPolicy?: boolean },
): Promise<void> {
  await page.route(url, async (route) => {
    const response = await route.fetch();
    const headers = response.headers();
    if (change.withoutPolicy) delete headers["content-security-policy"];
    const body = await response.text();
    await route.fulfill({ response, headers, body: change.body?.(body) ?? body });
  });
}

// A name that no real website can have (RFC 2606). The test answers for it, so nothing leaves the
// computer. A server on this computer would not do: the browser keeps a rewritten page away from
// it by itself, so its script would not run without the policy either.
const otherScript = "http://another-website.test/script.js";

/** Scripts that someone has managed to put into a page. Each one writes down that it ran. */
const addedScripts = `
  <script>(window.ran ??= []).push("script in the page")</script>
  <script nonce="AAAAAAAAAAAAAAAAAAAAAA==">(window.ran ??= []).push("script with a guessed nonce")</script>
  <img src="data:," alt="" onerror="(window.ran ??= []).push('handler on an element')">
  <script src="${otherScript}"></script>
`;

/** Opens `path` with the scripts in it. */
async function openWithAddedScripts(
  page: Page,
  url: string,
  { withoutPolicy = false } = {},
): Promise<void> {
  await page.route(otherScript, (route) =>
    route.fulfill({
      contentType: "text/javascript",
      body: `(window.ran ??= []).push("script of another website")`,
    }),
  );
  await rewrite(page, url, {
    withoutPolicy,
    body: (body) => body.replace("</body>", `${addedScripts}</body>`),
  });
  await page.goto(url, { waitUntil: "load" });
}

const whatRan = (page: Page) =>
  page.evaluate(() => [...((window as { ran?: string[] }).ran ?? [])].toSorted());

const allAdded = [
  "handler on an element",
  "script in the page",
  "script of another website",
  "script with a guessed nonce",
];

for (const [path] of pages) {
  test(`FR-019 a script added to ${path} does not run`, async ({ page, baseURL }) => {
    await openWithAddedScripts(page, `${baseURL}${path}`);
    expect(await whatRan(page), "added scripts that ran").toEqual([]);
  });
}

// Without this, a mistake in the added scripts would look like a page that stops them.
test("FR-019 the added scripts of these tests do run on a page without a policy", async ({
  page,
  baseURL,
}) => {
  await openWithAddedScripts(page, `${baseURL}/`, { withoutPolicy: true });
  await expect.poll(() => whatRan(page)).toEqual(allAdded);
});

/** Opens another website that shows `target` in a frame, and reports what became of the frame. */
async function frameFromOtherWebsite(page: Page, otherUrl: string, target: string) {
  const answered: number[] = [];
  const refused: string[] = [];
  page.on("response", (response) => {
    if (response.url() === target) answered.push(response.status());
  });
  page.on("requestfailed", (request) => {
    if (request.url() === target) refused.push(request.failure()!.errorText);
  });
  await page.goto(`${otherUrl}/?src=${encodeURIComponent(target)}`, { waitUntil: "load" });
  return { answered, refused };
}

test("FR-019 another website cannot show the login address in a frame", async ({
  page,
  baseURL,
}) => {
  await withOtherWebsite(async (otherUrl) => {
    const target = `${baseURL}/log-in`;
    const { answered, refused } = await frameFromOtherWebsite(page, otherUrl, target);
    // The app has answered, and the browser has thrown the answer away because of its headers.
    await expect
      .poll(() => refused, { message: "why the browser dropped the frame" })
      .toEqual(["net::ERR_BLOCKED_BY_RESPONSE"]);
    expect(answered, "answers of the app for the frame").toHaveLength(1);
    await expect(page.frameLocator("iframe").getByRole("main")).toHaveCount(0);
  });
});

// Without this, a frame that fails for another reason would look like a refused one.
test("FR-019 the frame of these tests does show the login address without a policy", async ({
  page,
  baseURL,
}) => {
  await withOtherWebsite(async (otherUrl) => {
    const target = `${baseURL}/log-in`;
    await rewrite(page, target, { withoutPolicy: true });
    const { refused } = await frameFromOtherWebsite(page, otherUrl, target);
    await expect(page.frameLocator("iframe").getByRole("main")).toBeVisible();
    expect(refused).toEqual([]);
  });
});

// ---------------------------------------------------------------------------------------------
// No blocked content of the app's own

/** Collects what the browser blocks from now on, on this page and on those it goes to. */
async function watchBlockedContent(page: Page): Promise<string[]> {
  const blocked: string[] = [];
  await page.exposeFunction("reportBlocked", (what: string) => blocked.push(what));
  await page.addInitScript(() => {
    const report = (window as unknown as { reportBlocked(what: string): void }).reportBlocked;
    document.addEventListener("securitypolicyviolation", (event) =>
      report(`${event.violatedDirective} blocked ${event.blockedURI} on ${location.pathname}`),
    );
  });
  // Also what the browser only writes down.
  page.on("console", (message) => {
    if (message.text().includes("Content Security Policy")) blocked.push(message.text());
  });
  return blocked;
}

/** Waits for everything that the page loads, and for the reports about it. */
async function settle(page: Page): Promise<void> {
  await page.waitForLoadState("networkidle");
  await page.evaluate(async () => {
    await document.fonts.ready;
    await new Promise((done) => requestAnimationFrame(() => setTimeout(done)));
  });
}

/** Without a policy nothing is ever blocked, so finding nothing would prove nothing. */
async function expectPolicy(response: Response): Promise<void> {
  expect(
    await response.headerValue("content-security-policy"),
    `the policy of ${response.url()}`,
  ).not.toBeNull();
}

test("SC-007 blocked content is noticed by these tests", async ({ page, baseURL }) => {
  const blocked = await watchBlockedContent(page);
  await page.route(`${baseURL}/status`, async (route) => {
    const response = await route.fetch();
    const headers = { ...response.headers(), "content-security-policy": "default-src 'none'" };
    await route.fulfill({ response, headers });
  });
  await page.goto("/status");
  await settle(page);
  expect(blocked.join("\n")).toMatch(/script-src\S* blocked/);
  expect(blocked.join("\n")).toMatch(/style-src\S* blocked/);
});

for (const [path] of pages) {
  test(`SC-007 ${path} has no blocked content`, async ({ page }) => {
    const blocked = await watchBlockedContent(page);
    const response = (await page.goto(path))!;
    await expectPolicy(response);
    await settle(page);
    expect(blocked).toEqual([]);
  });
}

test("SC-007 the page of an unexpected error has no blocked content", async ({ page }) => {
  const blocked = await watchBlockedContent(page);
  await expectPolicy(await openUnexpectedError(page));
  await settle(page);
  expect(blocked).toEqual([]);
});

test("SC-007 using the app without a new page load blocks nothing", async ({ page, context }) => {
  const blocked = await watchBlockedContent(page);
  await expectPolicy((await page.goto("/status"))!);
  await openStatus(page);

  // A refresh, then a lost connection with its error page, then back.
  await refreshButton(page).click();
  await settle(page);
  await context.setOffline(true);
  await refreshButton(page).click();
  const retry = page.getByRole("main").getByRole("button");
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("No connection");
  await context.setOffline(false);
  await retry.click();
  await expect(refreshButton(page)).toBeVisible();

  // To the start page inside the app.
  await page.getByRole("banner").getByRole("link", { name: productName(), exact: true }).click();
  await expect(page).toHaveURL(/\/$/);
  await settle(page);
  expect(blocked).toEqual([]);
});
