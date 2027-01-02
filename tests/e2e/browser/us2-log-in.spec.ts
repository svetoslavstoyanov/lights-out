import { type BrowserContext, type Page } from "@playwright/test";
import {
  button,
  createAccount,
  type Details,
  emailField,
  errorTitle,
  expectAccountPage,
  fillLogIn,
  heading,
  link,
  logIn,
  logInButton,
  logInToAccount,
  main,
  newPassword,
  open,
  passwordField,
  askedToLogIn,
  text,
} from "../support/accounts.ts";
import { bannerLink } from "../support/checks.ts";
import { expect, test } from "../support/connection.ts";
import { formOf, sendFromOtherWebsite } from "../support/other-website.ts";
import { productName, shown } from "../support/status.ts";

// User story 2 of specs/002-accounts, as a player meets it: the main path, the main error and what
// only a browser can show about the session. The browser cannot move the clock of the app, so the
// times of a session and of a lock are in the API tests.

test.describe.configure({ timeout: 60_000 });
// A control that is missing fails the test soon, and not only at the end of its time.
test.use({ actionTimeout: 10_000 });

const needed = "Log in to see your account.";
const headerAccount = (page: Page) => bannerLink(page, "Account");
const logOutButton = (page: Page) => button(page, "Log out");
const sessionCookie = async (context: BrowserContext) =>
  (await context.cookies()).find((cookie) => cookie.name === "session");

const inOneCase = (lines: string[]) =>
  lines.map((line) => line.trim().toLowerCase()).filter(Boolean);

/** An account that the tests of one worker share. No test fails a login with it. */
let shared: Promise<Details> | undefined;

test("US2-AS1 US2-AS4 US2-AS6 a visitor of the account page logs in, stays logged in and sees only their own name and address", async ({
  page,
  context,
  browser,
  baseURL,
}) => {
  const account = await createAccount(browser);
  await page.goto("/account", { waitUntil: "networkidle" });
  await expect(page).toHaveURL(askedToLogIn);
  await expect(shown(page, needed)).toBeVisible();

  await logIn(page, account, { stay: true });

  await expectAccountPage(page, account);
  // Everything that can be read. The look may show a text in capitals (specs/005-redesign, FR-005),
  // so the case does not count here. The name and the address are compared exactly above.
  expect(inOneCase((await main(page).innerText()).split("\n"))).toEqual(
    inOneCase([
      "Your account",
      "Display name",
      account.displayName,
      "Email address",
      account.email,
      "Change display name",
      "Change password",
      "Log out",
      "Delete account",
    ]),
  );
  const cookie = (await sessionCookie(context))!;
  expect(cookie).toMatchObject({ httpOnly: true, sameSite: "Lax", path: "/" });
  const days = (cookie.expires - Date.now() / 1000) / 86_400;
  expect(days, "days that the browser keeps the cookie").toBeGreaterThan(399);

  // A return address of another website is ignored (edge case of the spec).
  const asked: string[] = [];
  await context.route("https://example.com/**", (route) => {
    asked.push(route.request().url());
    return route.fulfill({ contentType: "text/html", body: "<h1>Another website</h1>" });
  });
  await context.clearCookies();
  await open(page, `/log-in?next=${encodeURIComponent("https://example.com/")}`, "Log in");
  await logIn(page, account);
  await expect(page).toHaveURL(`${baseURL}/`);
  expect(asked, "requests to other websites").toEqual([]);
});

test("US2-AS2 a wrong password gets one general message and starts no session", async ({
  page,
  context,
  browser,
}) => {
  const account = await createAccount(browser);
  await open(page, "/log-in", "Log in");
  await logIn(page, { email: account.email, password: newPassword() });

  await expect(shown(page, text.wrongDetails)).toBeVisible();
  await expect(heading(page)).toHaveText("Log in");
  await expect(page).toHaveTitle(errorTitle("Log in"));
  await expect(emailField(page)).toHaveValue(account.email);
  await expect(passwordField(page)).toHaveValue("");
  expect(await sessionCookie(context), "no session").toBeUndefined();
});

test("US2-AS5 the back button after logging out does not show the account again", async ({
  page,
  browser,
}) => {
  const account = await (shared ??= createAccount(browser));
  await logInToAccount(page, account);
  await logOutButton(page).click();
  await expect(page).toHaveURL("/");

  await page.goBack({ waitUntil: "networkidle" });
  await expect(page).toHaveURL(askedToLogIn);
  await expect(passwordField(page)).toBeVisible();
  await expect(page.locator("body")).not.toContainText(account.email);
  await expect(page.locator("body")).not.toContainText(account.displayName);
});

test("US2-AS4 FR-012 no page script, page, address or storage has the session key", async ({
  page,
  context,
  browser,
}) => {
  const account = await (shared ??= createAccount(browser));
  const bodies: Promise<string>[] = [];
  page.on("response", (response) => {
    bodies.push(
      response
        .text()
        .catch(() => "")
        .then((body) => `${response.url()}\n${body}`),
    );
  });
  const written: string[] = [];
  page.on("console", (message) => written.push(message.text()));

  await logInToAccount(page, account, { stay: true });
  // Also the data that SvelteKit loads for a navigation without a new page.
  await headerAccount(page).click();
  await bannerLink(page, productName()).click();
  await headerAccount(page).click();
  await expectAccountPage(page, account);
  await page.waitForLoadState("networkidle");

  const cookie = (await sessionCookie(context))!;
  const key = decodeURIComponent(cookie.value);
  expect(key.length, "length of the key").toBeGreaterThan(20);
  const readable = await page.evaluate(() =>
    JSON.stringify([document.cookie, { ...localStorage }, { ...sessionStorage }, location.href]),
  );
  const everything = [
    readable,
    await page.content(),
    ...written,
    ...(await Promise.all(bodies)),
  ].join("\n");
  for (const one of [cookie.value, key]) expect(everything).not.toContain(one);
  expect(readable).not.toContain("session=");
});

test("US2-AS8 FR-008 pointing at the header link 'Account' asks nothing of the private page", async ({
  page,
  browser,
}) => {
  // Only a request that needs a login is activity. A player whose pointer only passes over the
  // link has used nothing, so the session must not be kept alive by it.
  const account = await (shared ??= createAccount(browser));
  await logInToAccount(page, account);
  await page.goto("/terms", { waitUntil: "networkidle" });
  const asked: string[] = [];
  page.on("request", (request) => {
    const { pathname } = new URL(request.url());
    if (pathname.startsWith("/account")) asked.push(pathname);
  });

  await headerAccount(page).hover();
  // Longer than the app waits before it reacts to a pointer that stays.
  await page.waitForTimeout(1000);
  expect(asked, "requests for the account page after only pointing at its link").toEqual([]);

  // Without this, requests that the test cannot see would look like none.
  await headerAccount(page).click();
  await expectAccountPage(page, account);
  expect(asked.length, "requests seen when the link is chosen").toBeGreaterThan(0);
});

test("US2-AS8 FR-008 pointing at a link of an account page to a private page asks nothing of it", async ({
  page,
  browser,
}) => {
  const account = await (shared ??= createAccount(browser));
  await logInToAccount(page, account);
  const asked: string[] = [];
  page.on("request", (request) => {
    const { pathname } = new URL(request.url());
    if (pathname.startsWith("/account")) asked.push(pathname);
  });

  for (const [path, names] of [
    ["/account", ["Change display name", "Change password", "Delete account"]],
    ["/account/display-name", ["Back to your account"]],
    ["/account/password", ["Back to your account"]],
    ["/account/delete", ["Back to your account"]],
  ] as const) {
    await page.goto(path, { waitUntil: "networkidle" });
    asked.length = 0;
    for (const name of names) {
      await link(page, name).hover();
      // Longer than the app waits before it reacts to a pointer that stays.
      await page.waitForTimeout(500);
      expect(asked, `requests after only pointing at "${name}" on ${path}`).toEqual([]);

      // SvelteKit knows "false". What it does with another word, such as "off", it does not promise.
      const setting = await link(page, name).evaluate((node) =>
        node.closest("[data-sveltekit-preload-data]")!.getAttribute("data-sveltekit-preload-data"),
      );
      expect.soft(setting, `preload setting of "${name}" on ${path}`).toBe("false");
    }
  }
});

// Forms of other websites (research.md 11)

test("US2-AS1 a login form sent from another website is refused and starts no session", async ({
  page,
  context,
  browser,
}) => {
  const account = await (shared ??= createAccount(browser));
  await open(page, "/log-in", "Log in");
  await fillLogIn(page, account);
  const form = await formOf(page);
  expect(form.fields.map(([, one]) => one)).toContain(account.password);
  // The same form is accepted from our own page.
  await logInButton(page).click();
  await expectAccountPage(page, account);
  await context.clearCookies();

  expect(await sendFromOtherWebsite(page, form)).toBe(403);
  expect(await sessionCookie(context)).toBeUndefined();
});

test("US2-AS5 a logout form sent from another website is refused and the player stays logged in", async ({
  page,
  browser,
}) => {
  const account = await (shared ??= createAccount(browser));
  await logInToAccount(page, account);
  const form = await formOf(page);

  expect(await sendFromOtherWebsite(page, form)).toBe(403);
  await open(page, "/account", "Your account");
  await expectAccountPage(page, account);
});
