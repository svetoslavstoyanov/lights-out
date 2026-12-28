import { once } from "node:events";
import { createServer } from "node:http";
import type { AddressInfo } from "node:net";
import { type Browser, type BrowserContext, type Page } from "@playwright/test";
import {
  button,
  confirmWith,
  createAccount,
  type Details,
  errorTitle,
  heading,
  link,
  main,
  newDetails,
  newPassword,
  open,
  pageTitle,
  productDomain,
  sentForms,
  signUp,
  signUpForLink,
  text,
} from "../support/accounts.ts";
import {
  bannerLink,
  chooseTestLanguage,
  expectAccessible,
  expectFitsSmallScreen,
  expectTabOrder,
  expectTranslated,
  holdForms,
  openWithoutScriptsYet,
  tabTo,
  testWords,
  translations,
} from "../support/checks.ts";
import { connectionHeaders, expect, test } from "../support/connection.ts";
import { newEmail } from "../support/mail.ts";
import {
  announcement,
  offlineUrl,
  productName,
  shown,
  supportEmail,
  value,
} from "../support/status.ts";

// User story 2 of specs/002-accounts, as a player meets it, with the texts of "Pages of user
// story 2" in plan.md. The browser cannot move the clock of the app, so 24 hours without activity,
// 14 days and the end of the 15 minutes of a lock are in the API tests.

test.describe.configure({ timeout: 60_000 });
// A control that is missing fails the test soon, and not only at the end of its time.
test.use({ actionTimeout: 10_000 });

// ---------------------------------------------------------------------------------------------
// The texts, by their message key

/** A text of the message files, by its key. */
function fromMessages(key: string): string {
  return translations("en")[key] ?? `${key} is not in en.json`;
}

const english = {
  log_in_title: "Log in",
  log_in_confirmed: "Your email address is confirmed. You can now log in.",
  log_in_needed: "Log in to see your account.",
  form_email: "Email address",
  form_password: "Password",
  log_in_stay: "Stay logged in",
  log_in_submit: "Log in",
  log_in_busy: "Logging in…",
  log_in_no_account: "Do you not have an account yet?",
  sign_up_link: "Sign up",
  error_invalid_credentials:
    "The email address or password is wrong, or the email address is not confirmed yet. Please check what you typed and try again.",
  log_in_new_confirmation: "Get a new confirmation email",
  error_login_locked: "Too many attempts. Please wait 15 minutes or reset your password.",
  account_title: "Your account",
  sign_up_display_name: "Display name",
  account_log_out: "Log out",
  account_log_out_busy: "Logging out…",
  account_log_out_failed:
    "We could not log you out, so you may still be logged in. Please try again in a moment.",
  show_password: "Show password",
  header_account: "Account",
  validationFailed: "Some details need a change. Please check them and try again.",
  required: "Please fill this in.",
  invalidEmail: "Please enter an email address, such as name@example.com.",
  passwordTooLong: "Please use at most 128 characters.",
  // The parts of story 3, from the message files.
  log_in_forgot: fromMessages("log_in_forgot"),
  forgot_password_title: fromMessages("forgot_password_title"),
};

/** The message keys of the names above that are not keys themselves. */
const otherKeys: Partial<Record<keyof typeof english, string>> = {
  show_password: "form_show_password",
  header_account: "layout_account",
  validationFailed: "error_validation_failed",
  required: "error_field_required",
  invalidEmail: "error_field_invalid_email",
  passwordTooLong: "error_field_password_too_long",
};

type Words = typeof english;

const keys = Object.fromEntries(
  Object.keys(english).map((name) => [name, otherKeys[name as keyof Words] ?? name]),
) as Record<keyof Words, string>;

const tooManyMessage = /^Too many attempts\. Please try again in \d+ minutes?\.$/;
const unreachable = "We cannot be reached right now. Please try again in a moment.";

// ---------------------------------------------------------------------------------------------
// What a player finds

const emailInput = (page: Page, w: Words = english) =>
  main(page).getByLabel(w.form_email, { exact: true });
const passwordInput = (page: Page, w: Words = english) =>
  main(page).getByLabel(w.form_password, { exact: true });
const stayBox = (page: Page, w: Words = english) =>
  main(page).getByRole("checkbox", { name: w.log_in_stay, exact: true });
const logInButton = (page: Page, w: Words = english) => button(page, w.log_in_submit);
const logOutButton = (page: Page, w: Words = english) => button(page, w.account_log_out);
const headerAccount = (page: Page, w: Words = english) => bannerLink(page, w.header_account);

/** Where the browser is: the path and the query, with the query decoded. */
const addressOf = (page: Page) => {
  const url = new URL(page.url());
  return { path: url.pathname, ...Object.fromEntries(url.searchParams) };
};

const expectAddress = (page: Page, expected: Record<string, string>) =>
  expect.poll(() => addressOf(page), { message: "the address of the page" }).toEqual(expected);

async function expectLogInPage(page: Page, w: Words = english): Promise<void> {
  await expect(heading(page)).toHaveText(w.log_in_title);
  await expect(passwordInput(page, w)).toBeVisible();
}

async function fillLogIn(
  page: Page,
  { email, password }: { email: string; password: string },
  { stay = false, w = english } = {},
): Promise<void> {
  await emailInput(page, w).fill(email);
  await passwordInput(page, w).fill(password);
  if (stay) await stayBox(page, w).check();
}

/** Fills in the login form of the page that is open, and sends it. */
async function logIn(
  page: Page,
  details: { email: string; password: string },
  options: { stay?: boolean; w?: Words } = {},
): Promise<void> {
  await fillLogIn(page, details, options);
  await logInButton(page, options.w).click();
}

/** Sends the form and waits for the answer of the server. */
async function logInAndWait(page: Page, details: { email: string; password: string }) {
  const answered = page.waitForResponse((one) => one.request().method() === "POST");
  await logIn(page, details);
  return answered;
}

async function expectAccountPage(page: Page, details: Details, w: Words = english): Promise<void> {
  await expect(heading(page)).toHaveText(w.account_title);
  expect(new URL(page.url()).pathname).toBe("/account");
  await expect(value(main(page), w.sign_up_display_name)).toHaveText(details.displayName);
  await expect(value(main(page), w.form_email)).toHaveText(details.email);
}

/** From the login page to the account page. */
async function logInToAccount(page: Page, details: Details, { stay = false } = {}) {
  await open(page, "/log-in", english.log_in_title);
  await logIn(page, details, { stay });
  await expectAccountPage(page, details);
}

const sessionCookie = async (context: BrowserContext) =>
  (await context.cookies()).find((cookie) => cookie.name === "session");

/** Opens `/account` with only these cookies, as a new visit would, and returns the page. */
async function visitWith(
  browser: Browser,
  cookies: Awaited<ReturnType<BrowserContext["cookies"]>>,
): Promise<{ page: Page; context: BrowserContext }> {
  const context = await browser.newContext({
    extraHTTPHeaders: connectionHeaders(),
    storageState: { cookies, origins: [] },
  });
  const page = await context.newPage();
  await page.goto("/account", { waitUntil: "networkidle" });
  return { page, context };
}

/** An account that the tests of one worker share. Only tests that never fail a login use it. */
let shared: Promise<Details> | undefined;
const sharedAccount = (browser: Browser) => (shared ??= createAccount(browser));

/** One account that is confirmed, one that is not, and an address without an account. */
async function failingLogIns(page: Page, browser: Browser) {
  const confirmed = await createAccount(browser);
  const unconfirmed = newDetails();
  await signUp(page, unconfirmed);
  return [
    ["a wrong password", { email: confirmed.email, password: newPassword() }],
    ["an unknown address", { email: newEmail(), password: newPassword() }],
    ["the right password of an unconfirmed account", unconfirmed],
  ] as const;
}

/** Everything that a failed login shows, except what was typed. */
async function whatIsShown(page: Page) {
  return {
    title: await page.title(),
    text: await main(page).innerText(),
    links: await main(page)
      .getByRole("link")
      .evaluateAll((all) => all.map((one) => (one as HTMLAnchorElement).pathname)),
  };
}

// ---------------------------------------------------------------------------------------------
// The scenarios, each with and without JavaScript

for (const javaScript of [true, false]) {
  test.describe(javaScript ? "with JavaScript" : "without JavaScript", () => {
    test.use({ javaScriptEnabled: javaScript });

    test("US2-AS1 the login page has its fields, texts and link", async ({ page }) => {
      const response = await open(page, "/log-in", english.log_in_title);
      expect(response.headers()["cache-control"]).toContain("no-store");
      await expect(page).toHaveTitle(pageTitle(english.log_in_title));

      await expect(emailInput(page)).toHaveAttribute("type", "email");
      await expect(emailInput(page)).toHaveAttribute("autocomplete", "username");
      await expect(passwordInput(page)).toHaveAttribute("type", "password");
      await expect(passwordInput(page)).toHaveAttribute("autocomplete", "current-password");
      for (const field of [emailInput(page), passwordInput(page)]) {
        await expect(field).toHaveAttribute("required", "");
        await expect(field).toHaveAccessibleDescription("");
      }
      await expect(stayBox(page)).not.toBeChecked();
      await expect(stayBox(page)).not.toHaveAttribute("required");
      await expect(logInButton(page)).toBeVisible();

      await expect(main(page)).toContainText(english.log_in_no_account);
      await expect(main(page).getByRole("link")).toHaveText([
        english.log_in_forgot,
        english.sign_up_link,
      ]);
      await link(page, english.sign_up_link).click();
      await expect(heading(page)).toHaveText(text.signUpTitle);
    });

    test("US2-AS1 the right details without a return address lead to the account page", async ({
      page,
      browser,
    }) => {
      const account = await createAccount(browser);
      await open(page, "/log-in", english.log_in_title);
      await logIn(page, account);

      await expectAccountPage(page, account);
      await expectAddress(page, { path: "/account" });
    });

    test("US1-AS2 US2-AS1 a player can log in right after confirming, and gets to the account page", async ({
      page,
    }) => {
      const account = newDetails();
      await page.goto(await signUpForLink(page, account));
      await confirmWith(page, account.password);
      await expect(shown(page, english.log_in_confirmed)).toBeVisible();

      await logIn(page, account);
      await expectAccountPage(page, account);
      await expectAddress(page, { path: "/account" });
    });

    test("US2-AS1 the email address counts in capital letters and with spaces around it", async ({
      page,
      browser,
    }) => {
      const account = await createAccount(browser);
      await open(page, "/log-in", english.log_in_title);
      await logIn(page, { email: ` ${account.email.toUpperCase()} `, password: account.password });
      await expectAccountPage(page, account);
    });

    test("US2-AS1 the player goes back to the page in the return address, with its query", async ({
      page,
      browser,
    }) => {
      const account = await sharedAccount(browser);
      for (const [next, expected] of [
        ["/status", { path: "/status" }],
        ["/terms?from=log-in&page=2", { path: "/terms", from: "log-in", page: "2" }],
      ] as const) {
        await open(page, `/log-in?next=${encodeURIComponent(next)}`, english.log_in_title);
        await expect(shown(page, english.log_in_needed)).toHaveCount(0);
        await logIn(page, account);
        await expectAddress(page, expected);
      }
    });

    test("US2-AS2 US2-AS3 wrong details and an unconfirmed account get the same message, link and title", async ({
      page,
      browser,
    }) => {
      const cases = await failingLogIns(page, browser);
      const seen: { status: number; shown: Awaited<ReturnType<typeof whatIsShown>> }[] = [];
      for (const [name, details] of cases) {
        await test.step(name, async () => {
          await open(page, "/log-in", english.log_in_title);
          await stayBox(page).check();
          const response = await logInAndWait(page, details);

          await expect(shown(page, english.error_invalid_credentials)).toBeVisible();
          await expectLogInPage(page);
          await expect(page).toHaveTitle(errorTitle(english.log_in_title));
          await expect(main(page).getByRole("link")).toHaveText([
            english.log_in_new_confirmation,
            english.log_in_forgot,
            english.sign_up_link,
          ]);
          await expect(emailInput(page)).toHaveValue(details.email);
          await expect(stayBox(page)).toBeChecked();
          await expect(passwordInput(page)).toHaveValue("");
          expect(await page.content()).not.toContain(details.password);
          expect(response.headers()["cache-control"]).toContain("no-store");
          expect(await sessionCookie(page.context()), "no session").toBeUndefined();
          seen.push({ status: response.status(), shown: await whatIsShown(page) });
        });
      }
      expect(seen[1], "an unknown address").toEqual(seen[0]);
      expect(seen[2], "an unconfirmed account").toEqual(seen[0]);
    });

    test("US2-AS3 the message of a failed login leads to a new confirmation link", async ({
      page,
    }) => {
      const account = newDetails();
      await signUp(page, account);
      await open(page, "/log-in", english.log_in_title);
      await logIn(page, account);
      await link(page, english.log_in_new_confirmation).click();
      await expect(heading(page)).toHaveText(text.newLinkTitle);
      expect(new URL(page.url()).pathname).toBe("/confirm-email/new");
    });

    test("US2-AS2 missing and wrong fields are shown at their fields, and the address stays", async ({
      page,
    }) => {
      await open(page, "/log-in", english.log_in_title);
      const sent = sentForms(page);
      await logInButton(page).click();
      await expect(emailInput(page)).toHaveAccessibleDescription(english.required);
      await expect(passwordInput(page)).toHaveAccessibleDescription(english.required);
      await expect(shown(page, english.validationFailed)).toBeVisible();
      await expect(page).toHaveTitle(errorTitle(english.log_in_title));

      await emailInput(page).fill("name.example");
      await passwordInput(page).fill("x".repeat(129));
      await logInButton(page).click();
      await expect(emailInput(page)).toHaveAccessibleDescription(english.invalidEmail);
      await expect(passwordInput(page)).toHaveAccessibleDescription(english.passwordTooLong);
      await expect(emailInput(page)).toHaveValue("name.example");
      await expect(shown(page, english.error_invalid_credentials)).toHaveCount(0);
      // With JavaScript, the browser finds these problems and sends nothing.
      expect(sent).toHaveLength(javaScript ? 0 : 2);
    });

    // The rules for a new password do not apply here (plan.md, "Checks").
    test("US2-AS2 a short password with other letters is sent and is only wrong", async ({
      page,
    }) => {
      await open(page, "/log-in", english.log_in_title);
      await logIn(page, { email: newEmail(), password: "é" });
      await expect(shown(page, english.error_invalid_credentials)).toBeVisible();
      await expect(passwordInput(page)).toHaveAccessibleDescription("");
    });

    test("US2-AS1 a failed try keeps the return address, and the right password then follows it", async ({
      page,
      browser,
    }) => {
      const account = await createAccount(browser);
      await open(page, "/log-in?next=%2Fstatus", english.log_in_title);
      await logInAndWait(page, { email: account.email, password: newPassword() });
      await expect(shown(page, english.error_invalid_credentials)).toBeVisible();

      await passwordInput(page).fill(account.password);
      await logInButton(page).click();
      await expectAddress(page, { path: "/status" });
    });

    // The message goes with the first try, so only the address shows that `done` is still there.
    test("US2-AS2 a failed try keeps `done` in the address and takes its message away", async ({
      page,
    }) => {
      await open(page, "/log-in?done=confirmed", english.log_in_title);
      await expect(shown(page, english.log_in_confirmed)).toBeVisible();
      await logInAndWait(page, { email: newEmail(), password: newPassword() });

      await expect(shown(page, english.error_invalid_credentials)).toBeVisible();
      await expect(shown(page, english.log_in_confirmed)).toHaveCount(0);
      expect(new URL(page.url()).searchParams.get("done")).toBe("confirmed");
    });

    test("US2-AS6 the account page sends a visitor to log in and then shows it", async ({
      page,
      browser,
    }) => {
      const account = await createAccount(browser);
      const response = (await page.goto("/account", { waitUntil: "networkidle" }))!;
      expect(response.status()).toBe(200);
      await expectLogInPage(page);
      await expectAddress(page, { path: "/log-in", next: "/account" });
      await expect(shown(page, english.log_in_needed)).toBeVisible();

      // A failed try takes the message away, and keeps the way back.
      await logInAndWait(page, { email: account.email, password: newPassword() });
      await expect(shown(page, english.error_invalid_credentials)).toBeVisible();
      await expect(shown(page, english.log_in_needed)).toHaveCount(0);

      await passwordInput(page).fill(account.password);
      await logInButton(page).click();
      await expectAccountPage(page, account);
      await expectAddress(page, { path: "/account" });
    });

    test("US2-AS6 after confirming, only that message shows, also on the way to the account", async ({
      page,
    }) => {
      await open(page, "/log-in?done=confirmed&next=%2Faccount", english.log_in_title);
      await expect(shown(page, english.log_in_confirmed)).toBeVisible();
      await expect(shown(page, english.log_in_needed)).toHaveCount(0);
    });

    test("FR-014 FR-015 the account page shows the player's own name and address, and nothing else", async ({
      page,
      browser,
    }) => {
      const other = await createAccount(browser);
      const account = await createAccount(browser);
      await logInToAccount(page, account);

      const response = (await page.reload({ waitUntil: "networkidle" }))!;
      expect(response.headers()["cache-control"]).toContain("no-store");
      await expectAccountPage(page, account);
      await expect(page).toHaveTitle(pageTitle(english.account_title));
      const lines = (await main(page).innerText()).split("\n").map((line) => line.trim());
      expect(lines.filter(Boolean)).toEqual([
        english.account_title,
        english.sign_up_display_name,
        account.displayName,
        english.form_email,
        account.email,
        english.account_log_out,
      ]);
      const content = await page.content();
      expect(content).not.toContain(other.email);
      expect(content).not.toContain(account.password);
    });

    test("US2-AS1 a player who is logged in gets the same login form", async ({
      page,
      browser,
    }) => {
      const account = await sharedAccount(browser);
      await logInToAccount(page, account);
      await open(page, "/log-in", english.log_in_title);
      await expectLogInPage(page);
      await expect(logInButton(page)).toBeVisible();
    });

    test("US2-AS4 with 'Stay logged in' a reopened browser is still logged in", async ({
      page,
      context,
      browser,
    }) => {
      const account = await sharedAccount(browser);
      await logInToAccount(page, account, { stay: true });

      const cookie = (await sessionCookie(context))!;
      expect(cookie).toMatchObject({ httpOnly: true, sameSite: "Lax", path: "/", secure: false });
      const days = (cookie.expires - Date.now() / 1000) / 86_400;
      expect(days, "days that the browser keeps the cookie").toBeGreaterThan(399);
      expect(days).toBeLessThanOrEqual(400.01);

      // A browser that is closed keeps only the cookies with an end.
      const kept = (await context.cookies()).filter((one) => one.expires !== -1);
      const again = await visitWith(browser, kept);
      try {
        await expectAccountPage(again.page, account);
      } finally {
        await again.context.close();
      }
    });

    test("US2-AS8 FR-008 without 'Stay logged in' a reopened browser has to log in again", async ({
      page,
      context,
      browser,
    }) => {
      const account = await sharedAccount(browser);
      await logInToAccount(page, account);

      const cookie = (await sessionCookie(context))!;
      expect(cookie).toMatchObject({ httpOnly: true, sameSite: "Lax", path: "/", secure: false });
      expect(cookie.expires, "a cookie that ends with the browser").toBe(-1);

      const kept = (await context.cookies()).filter((one) => one.expires !== -1);
      const again = await visitWith(browser, kept);
      try {
        await expectLogInPage(again.page);
        await expectAddress(again.page, { path: "/log-in", next: "/account" });
      } finally {
        await again.context.close();
      }
    });

    test("US2-AS5 logging out leads to the home page and ends the session on the server", async ({
      page,
      context,
      browser,
    }) => {
      const account = await sharedAccount(browser);
      await logInToAccount(page, account, { stay: true });
      const copy = await context.cookies();

      await logOutButton(page).click();
      await expectAddress(page, { path: "/" });
      expect(await sessionCookie(context), "the cookie is removed").toBeUndefined();

      await page.goto("/account", { waitUntil: "networkidle" });
      await expectLogInPage(page);
      // Also a copy of the cookie no longer works.
      const again = await visitWith(browser, copy);
      try {
        await expectLogInPage(again.page);
        await expect(again.page.locator("body")).not.toContainText(account.email);
      } finally {
        await again.context.close();
      }
    });

    test("US2-AS5 after logging out, a second tab has to log in again", async ({
      page,
      context,
      browser,
    }) => {
      const account = await sharedAccount(browser);
      await logInToAccount(page, account);
      const second = await context.newPage();
      await open(second, "/account", english.account_title);

      await logOutButton(page).click();
      await expectAddress(page, { path: "/" });

      await second.reload({ waitUntil: "networkidle" });
      await expectLogInPage(second);
      await expectAddress(second, { path: "/log-in", next: "/account" });
      await expect(second.locator("body")).not.toContainText(account.email);
    });

    test("US2-AS5 logging out again in a second tab leads to the home page without an error", async ({
      page,
      context,
      browser,
    }) => {
      const account = await sharedAccount(browser);
      await logInToAccount(page, account);
      const second = await context.newPage();
      await open(second, "/account", english.account_title);
      await logOutButton(page).click();
      await expectAddress(page, { path: "/" });

      await logOutButton(second).click();
      await expectAddress(second, { path: "/" });
      await expect(heading(second)).toBeVisible();
      await expect(second.getByText(english.account_log_out_failed)).toHaveCount(0);
      await expect(second).not.toHaveTitle(/^Error/);
    });

    test("US2-AS5 logging out with the cookie of an ended session removes the cookie", async ({
      page,
      context,
      browser,
    }) => {
      const account = await sharedAccount(browser);
      await logInToAccount(page, account);
      const copy = (await sessionCookie(context))!;
      const second = await context.newPage();
      await open(second, "/account", english.account_title);
      await logOutButton(second).click();
      await expectAddress(second, { path: "/" });
      // The browser still sends the key of the session that has ended.
      await context.addCookies([copy]);

      await logOutButton(page).click();
      await expectAddress(page, { path: "/" });
      await expect(page).not.toHaveTitle(/^Error/);
      expect(await sessionCookie(context), "the cookie is removed").toBeUndefined();
    });

    test("US2-AS5 the back button after logging out does not show the account again", async ({
      page,
      browser,
    }) => {
      const account = await sharedAccount(browser);
      await logInToAccount(page, account);
      await logOutButton(page).click();
      await expectAddress(page, { path: "/" });

      await page.goBack({ waitUntil: "networkidle" });
      await expectAddress(page, { path: "/log-in", next: "/account" });
      await expectLogInPage(page);
      await expect(page.locator("body")).not.toContainText(account.email);
      await expect(page.locator("body")).not.toContainText(account.displayName);
    });

    test("US2-AS8 an open page whose session has ended asks to log in at the next click", async ({
      page,
      context,
      browser,
    }) => {
      const account = await sharedAccount(browser);
      await logInToAccount(page, account);
      const second = await context.newPage();
      await open(second, "/account", english.account_title);
      await open(page, "/status", `${productName()} status`);

      await logOutButton(second).click();
      await expectAddress(second, { path: "/" });
      await headerAccount(page).click();

      await expectAddress(page, { path: "/log-in", next: "/account" });
      await expect(shown(page, english.log_in_needed)).toBeVisible();
      if (javaScript) {
        await expect(announcement(page)).toContainText(english.log_in_needed);
      }
      await logIn(page, account);
      await expectAccountPage(page, account);
    });

    test("US2-AS6 the header link 'Account' leads a visitor to log in and a player to the account", async ({
      page,
      browser,
    }) => {
      const account = await sharedAccount(browser);
      const paths = ["/", "/status", "/sign-up", "/terms", "/log-in", "/no-such-page"];
      for (const path of paths) {
        await page.goto(path, { waitUntil: "networkidle" });
        await headerAccount(page).click();
        await expectAddress(page, { path: "/log-in", next: "/account" });
        await expect(shown(page, english.log_in_needed), `from ${path}`).toBeVisible();
      }
      await logInToAccount(page, account);
      for (const path of [...paths, "/account"]) {
        await page.goto(path, { waitUntil: "networkidle" });
        await headerAccount(page).click();
        await expectAccountPage(page, account);
      }
    });

    // With the same answer for a wrong password, an unknown address and an unconfirmed account.
    test("US2-AS7 after 5 failed logins the right password is refused too, for every address", async ({
      page,
      browser,
    }) => {
      const account = await createAccount(browser);
      const seen: { status: number; shown: Awaited<ReturnType<typeof whatIsShown>> }[] = [];
      for (const [name, email] of [
        ["an account", account.email],
        ["no account", newEmail()],
      ]) {
        await test.step(name, async () => {
          await open(page, "/log-in", english.log_in_title);
          for (let attempt = 1; attempt <= 5; attempt++) {
            await logInAndWait(page, { email, password: `wrong-password-${attempt}` });
            await expect(shown(page, english.error_invalid_credentials)).toBeVisible();
            await expect(passwordInput(page)).toHaveValue("");
          }
          const response = await logInAndWait(page, { email, password: account.password });

          await expect(shown(page, english.error_login_locked)).toBeVisible();
          await expect(shown(page, english.error_invalid_credentials)).toHaveCount(0);
          await expect(page).toHaveTitle(errorTitle(english.log_in_title));
          // No link to a new confirmation email, but the one to a reset.
          await expect(main(page).getByRole("link")).toHaveText([
            english.forgot_password_title,
            english.log_in_forgot,
            english.sign_up_link,
          ]);
          await expect(emailInput(page)).toHaveValue(email);
          await expect(passwordInput(page)).toHaveValue("");
          expect(await page.content()).not.toContain(account.password);
          expect(await sessionCookie(page.context())).toBeUndefined();
          seen.push({ status: response.status(), shown: await whatIsShown(page) });
        });
      }
      expect(seen[1], "an address without an account").toEqual(seen[0]);
    });

    test("FR-010 after 30 logins from one connection, the page says when to try again", async ({
      page,
      baseURL,
    }) => {
      await open(page, "/log-in", english.log_in_title);
      for (let sent = 0; sent < 30; sent++) {
        const response = await page.request.post("/log-in", {
          form: { email: newEmail(), password: newPassword() },
          headers: { origin: baseURL!, accept: "text/html" },
          maxRedirects: 0,
        });
        expect(response.status(), `login ${sent + 1}`).toBe(401);
      }
      const email = newEmail();
      await logIn(page, { email, password: newPassword() }, { stay: true });

      await expect(main(page).getByText(tooManyMessage)).toBeVisible();
      await expect(page).toHaveTitle(errorTitle(english.log_in_title));
      await expect(emailInput(page)).toHaveValue(email);
      await expect(stayBox(page)).toBeChecked();
      await expect(passwordInput(page)).toHaveValue("");
    });

    test("US2-AS1 when the service cannot be reached, the page opens and keeps what was typed", async ({
      page,
    }) => {
      const email = newEmail();
      await open(page, `${offlineUrl()}/log-in`, english.log_in_title);
      await logIn(page, { email, password: newPassword() }, { stay: true });

      await expect(shown(page, unreachable)).toBeVisible();
      await expect(page).toHaveTitle(errorTitle(english.log_in_title));
      await expect(emailInput(page)).toHaveValue(email);
      await expect(stayBox(page)).toBeChecked();
      await expect(passwordInput(page)).toHaveValue("");
    });

    test("US2-AS6 when the service cannot be reached, the account page shows the error page", async ({
      page,
      context,
      browser,
    }) => {
      const account = await sharedAccount(browser);
      await logInToAccount(page, account);
      // A cookie counts for every port of an address, so the second web server gets it too.
      await page.goto(`${offlineUrl()}/account`);
      await expect(heading(page)).toHaveText("No connection");
      await expect(page.locator("body")).not.toContainText(account.email);
      expect(await sessionCookie(context), "the player stays logged in").toBeDefined();
    });

    // The header link leads to the login page again, without a new page when JavaScript runs.
    // What was said about the last try does not belong to this visit (plan.md, "Arriving from
    // /account").
    test("US2-AS6 after a failed login, 'Account' in the header takes the error away", async ({
      page,
    }) => {
      for (const start of ["/log-in", "/log-in?next=%2Faccount"]) {
        await test.step(start, async () => {
          await open(page, start, english.log_in_title);
          await logInAndWait(page, { email: newEmail(), password: newPassword() });
          await expect(shown(page, english.error_invalid_credentials)).toBeVisible();
          await expect(page).toHaveTitle(errorTitle(english.log_in_title));

          await headerAccount(page).click();

          await expect(shown(page, english.log_in_needed)).toBeVisible();
          await expectAddress(page, { path: "/log-in", next: "/account" });
          await expect(shown(page, english.error_invalid_credentials)).toHaveCount(0);
          await expect(page).toHaveTitle(pageTitle(english.log_in_title));
        });
      }
    });

    // Without a correction of the address, the form would go to /account and log out again.
    test("US2-AS1 US2-AS5 after logging out and going back, the player can log in again", async ({
      page,
      browser,
    }) => {
      const account = await sharedAccount(browser);
      await logInToAccount(page, account);
      await logOutButton(page).click();
      await expectAddress(page, { path: "/" });
      await page.goBack({ waitUntil: "networkidle" });
      await expectAddress(page, { path: "/log-in", next: "/account" });

      await logIn(page, account);

      await expectAccountPage(page, account);
      await expectAddress(page, { path: "/account" });
      expect(await sessionCookie(page.context()), "logged in").toBeDefined();
    });

    test("FR-014 a second player in the same browser never sees the first player's account", async ({
      page,
      browser,
    }) => {
      const first = await createAccount(browser);
      const second = await sharedAccount(browser);
      await logInToAccount(page, first);
      await logOutButton(page).click();
      await expectAddress(page, { path: "/" });

      await headerAccount(page).click();
      await expectLogInPage(page);
      await logIn(page, second);
      await expectAccountPage(page, second);

      // Back through the whole history, also to the account page that the first player saw.
      for (let step = 1; step <= 4; step++) {
        await page.goBack({ waitUntil: "networkidle" });
        await expect(heading(page)).toBeVisible();
        await expect(page.locator("body")).not.toContainText(first.email);
        await expect(page.locator("body")).not.toContainText(first.displayName);
      }
    });
  });
}

// ---------------------------------------------------------------------------------------------
// A return address of another website (spec.md, edge cases; contracts/web.md)

/** Answers every request to another website here, and writes it down. Nothing leaves the computer. */
async function keepOtherWebsitesAway(context: BrowserContext, baseURL: string): Promise<string[]> {
  const asked: string[] = [];
  await context.route(
    (url) => url.protocol.startsWith("http") && url.origin !== new URL(baseURL).origin,
    (route) => {
      asked.push(route.request().url());
      return route.fulfill({ contentType: "text/html", body: "<h1>Another website</h1>" });
    },
  );
  return asked;
}

const otherWebsites = [
  "https://example.com/",
  "http://example.com/account",
  "//example.com",
  "//example.com/account",
  "///example.com",
  "\\\\example.com",
  "/\\example.com",
  "\\/example.com",
  "/\\/example.com",
  "https:example.com",
  "/\t/example.com",
  "/\n/example.com",
  "/\r/example.com",
  "\t//example.com",
  " //example.com",
  "javascript:alert(1)",
  "data:text/html,hello",
  "example.com",
];

/** These are paths of this website for some readers and another website for careless ones. */
const trickyPaths = [
  "/%2F%2Fexample.com",
  "/%5C%5Cexample.com",
  "/..//example.com",
  "/.//example.com",
  "/%2e%2e//example.com",
  "/@example.com",
];

async function logInWithNext(
  page: Page,
  browser: Browser,
  baseURL: string,
  next: string,
): Promise<{ asked: string[]; dialogs: string[] }> {
  const account = await sharedAccount(browser);
  const asked = await keepOtherWebsitesAway(page.context(), baseURL);
  const dialogs: string[] = [];
  page.on("dialog", (dialog) => {
    dialogs.push(dialog.message());
    void dialog.dismiss();
  });
  await open(page, `/log-in?next=${encodeURIComponent(next)}`, english.log_in_title);
  await logIn(page, account);
  await expect
    .poll(() => new URL(page.url()).pathname, { message: "the page after logging in" })
    .not.toBe("/log-in");
  await page.waitForLoadState("networkidle");
  expect(await sessionCookie(page.context()), "logged in").toBeDefined();
  return { asked, dialogs };
}

for (const javaScript of [true, false]) {
  test.describe(`return address, ${javaScript ? "with" : "without"} JavaScript`, () => {
    test.use({ javaScriptEnabled: javaScript });

    for (const next of otherWebsites) {
      test(`US2-AS1 next=${JSON.stringify(next)} leads to the home page`, async ({
        page,
        browser,
        baseURL,
      }) => {
        const { asked, dialogs } = await logInWithNext(page, browser, baseURL!, next);
        expect(page.url()).toBe(`${baseURL}/`);
        expect(asked, "requests to other websites").toEqual([]);
        expect(dialogs).toEqual([]);
      });
    }

    for (const next of trickyPaths) {
      test(`US2-AS1 next=${JSON.stringify(next)} stays on this website`, async ({
        page,
        browser,
        baseURL,
      }) => {
        const { asked } = await logInWithNext(page, browser, baseURL!, next);
        expect(new URL(page.url()).origin).toBe(new URL(baseURL!).origin);
        expect(asked, "requests to other websites").toEqual([]);
      });
    }
  });
}

// ---------------------------------------------------------------------------------------------
// The session key and forms of other websites (FR-012, research.md 11)

test("US2-AS4 FR-012 no page script, page, address or storage has the session key", async ({
  page,
  context,
  browser,
}) => {
  const account = await sharedAccount(browser);
  const bodies: Promise<[string, string]>[] = [];
  page.on("response", (response) => {
    bodies.push(
      response
        .text()
        .catch(() => "")
        .then((body) => [response.url(), `${response.url()}\n${body}`]),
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
    ...(await Promise.all(bodies)).map(([, body]) => body),
  ].join("\n");
  for (const one of [cookie.value, key]) expect(everything).not.toContain(one);
  expect(readable).not.toContain("session=");
});

const inAttribute = (one: string) => one.replaceAll("&", "&amp;").replaceAll('"', "&quot;");

/** A website of someone else with a form that sends `fields` to `action`. */
async function withOtherForm(
  action: string,
  fields: [string, string][],
  use: (url: string) => Promise<void>,
): Promise<void> {
  const inputs = fields
    .map(
      ([name, one]) =>
        `<input type="hidden" name="${inAttribute(name)}" value="${inAttribute(one)}">`,
    )
    .join("");
  const server = createServer((_request, response) => {
    response.setHeader("content-type", "text/html");
    response.end(
      `<!doctype html><title>Another website</title><form method="post" action="${inAttribute(action)}">${inputs}<button>Win a prize</button></form>`,
    );
  });
  await once(server.listen(0, "127.0.0.1"), "listening");
  try {
    await use(`http://localhost:${(server.address() as AddressInfo).port}`);
  } finally {
    server.closeAllConnections();
    server.close();
  }
}

/** Where the form of the page goes, and what the browser would send with it. */
const formOf = (page: Page) =>
  main(page)
    .locator("form")
    .evaluate((form: HTMLFormElement) => ({
      action: form.action,
      fields: [...new FormData(form)].map(([name, one]) => [name, String(one)] as [string, string]),
    }));

async function sendFromOtherWebsite(page: Page, form: Awaited<ReturnType<typeof formOf>>) {
  let status: number | undefined;
  await withOtherForm(form.action, form.fields, async (url) => {
    await page.goto(url);
    const answered = page.waitForResponse((one) => one.request().method() === "POST");
    await page.getByRole("button", { name: "Win a prize" }).click();
    status = (await answered).status();
  });
  return status;
}

test("US2-AS1 a login form sent from another website is refused and starts no session", async ({
  page,
  context,
  browser,
}) => {
  const account = await sharedAccount(browser);
  await open(page, "/log-in", english.log_in_title);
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
  const account = await sharedAccount(browser);
  await logInToAccount(page, account);
  const form = await formOf(page);

  expect(await sendFromOtherWebsite(page, form)).toBe(403);
  await open(page, "/account", english.account_title);
  await expectAccountPage(page, account);
});

// ---------------------------------------------------------------------------------------------
// Sending, failures and focus, with JavaScript

test("US2-AS1 what was typed into the login form before the scripts had loaded is kept and sent", async ({
  page,
  browser,
}) => {
  const account = await sharedAccount(browser);
  const release = await openWithoutScriptsYet(page, "/log-in?next=%2Fstatus");
  await fillLogIn(page, account, { stay: true });
  await expect(button(page, english.show_password), "the page has not started yet").toHaveCount(0);

  release();
  await expect(button(page, english.show_password)).toBeVisible();
  await expect(emailInput(page)).toHaveValue(account.email);
  await expect(passwordInput(page)).toHaveValue(account.password);
  await expect(stayBox(page)).toBeChecked();
  await logInButton(page).click();
  await expectAddress(page, { path: "/status" });
});

test("US2-AS1 a lost connection keeps the whole login form, which can then be sent", async ({
  page,
  context,
  browser,
}) => {
  const account = await sharedAccount(browser);
  await open(page, "/log-in", english.log_in_title);
  await fillLogIn(page, account, { stay: true });
  await context.setOffline(true);
  await logInButton(page).click();

  await expect(shown(page, unreachable)).toBeVisible();
  await expect(page).toHaveTitle(errorTitle(english.log_in_title));
  await expect(emailInput(page)).toHaveValue(account.email);
  await expect(passwordInput(page)).toHaveValue(account.password);
  await expect(stayBox(page)).toBeChecked();

  await context.setOffline(false);
  await logInButton(page).click();
  await expectAccountPage(page, account);
});

test("US2-AS1 while logging in, nothing can be changed or sent twice", async ({
  page,
  browser,
}) => {
  const account = await sharedAccount(browser);
  await open(page, "/log-in", english.log_in_title);
  await fillLogIn(page, account, { stay: true });
  await button(page, english.show_password).click();
  const network = await holdForms(page);
  try {
    await passwordInput(page).press("Enter");

    await expect(button(page, english.log_in_busy)).toHaveAttribute("aria-disabled", "true");
    await expect(button(page, english.log_in_busy)).not.toHaveAttribute("disabled");
    await expect(announcement(page)).toHaveText(english.log_in_busy);
    for (const input of [emailInput(page), passwordInput(page)]) {
      await expect(input).toHaveAttribute("readonly");
      await expect(input).not.toHaveAttribute("disabled");
    }
    await expect(passwordInput(page)).toBeFocused();
    await expect(passwordInput(page)).toHaveAttribute("type", "password");
    await expect(stayBox(page)).toHaveAttribute("aria-disabled", "true");
    await stayBox(page).focus();
    await page.keyboard.press("Space");
    await expect(stayBox(page)).toBeChecked();
    await emailInput(page).press("Enter");
    await button(page, english.log_in_busy).click({ force: true });
  } finally {
    network.release();
  }
  await expectAccountPage(page, account);
  expect(network.sent, "forms that were sent").toHaveLength(1);
});

test("US2-AS5 while logging out, the form is not sent twice", async ({ page, browser }) => {
  const account = await sharedAccount(browser);
  await logInToAccount(page, account);
  const network = await holdForms(page);
  try {
    await logOutButton(page).focus();
    await page.keyboard.press("Enter");
    const busy = button(page, english.account_log_out_busy);
    await expect(busy).toHaveAttribute("aria-disabled", "true");
    await expect(busy).not.toHaveAttribute("disabled");
    await expect(busy).toBeFocused();
    await expect(announcement(page)).toHaveText(english.account_log_out_busy);
    await page.keyboard.press("Enter");
    await busy.click({ force: true });
  } finally {
    network.release();
  }
  await expectAddress(page, { path: "/" });
  expect(network.sent, "forms that were sent").toHaveLength(1);
});

/** What a log out that failed leaves on the screen (plan.md, "Log out fails"). */
async function expectLogOutFailed(page: Page, account: Details): Promise<void> {
  await expect(shown(page, english.account_log_out_failed)).toBeVisible();
  await expectAccountPage(page, account);
  await expect(page).toHaveTitle(errorTitle(english.account_title));
  await expect(logOutButton(page)).toBeFocused();
  await expect(announcement(page)).toContainText(english.account_log_out_failed);
}

test("US2-AS5 when the connection is lost, logging out says that it failed", async ({
  page,
  context,
  browser,
}) => {
  const account = await sharedAccount(browser);
  await logInToAccount(page, account);
  await context.setOffline(true);
  await logOutButton(page).click();

  await expectLogOutFailed(page, account);
  expect(await sessionCookie(context), "still logged in").toBeDefined();

  await context.setOffline(false);
  await logOutButton(page).click();
  await expectAddress(page, { path: "/" });
  expect(await sessionCookie(context)).toBeUndefined();
});

test("US2-AS5 when the API cannot be reached, logging out says that it failed", async ({
  page,
  context,
  browser,
}) => {
  const account = await sharedAccount(browser);
  await logInToAccount(page, account);
  // The form goes to the second web server, whose API has nothing listening, with the same cookie.
  await page.route("**/account**", async (route) => {
    const request = route.request();
    if (request.method() !== "POST") return route.fallback();
    const url = new URL(request.url());
    const origin = offlineUrl();
    const response = await route.fetch({
      url: `${origin}${url.pathname}${url.search}`,
      headers: { ...(await request.allHeaders()), origin, host: new URL(origin).host },
      maxRedirects: 0,
    });
    expect(response.status(), "not refused as a form of another website").not.toBe(403);
    await route.fulfill({ response });
  });
  await logOutButton(page).click();

  await expectLogOutFailed(page, account);
  expect(await sessionCookie(context), "still logged in").toBeDefined();
  await page.unrouteAll({ behavior: "wait" });
  await open(page, "/account", english.account_title);
});

test("SC-005 after a failed login, focus stays where it was and the message is announced", async ({
  page,
}) => {
  await open(page, "/log-in", english.log_in_title);
  await fillLogIn(page, { email: newEmail(), password: newPassword() });
  await passwordInput(page).press("Enter");

  await expect(shown(page, english.error_invalid_credentials)).toBeVisible();
  await expect(passwordInput(page)).toHaveValue("");
  await expect(passwordInput(page)).toBeFocused();
  await expect(announcement(page)).toContainText(english.error_invalid_credentials);
});

// The link changes the address, but not the page, so only an announcement tells a screen reader
// what has changed (plan.md, "Messages of arrival"). The login page is the first one opened here.
test("SC-005 'Account' on the login page announces why to log in", async ({ page }) => {
  await open(page, "/log-in", english.log_in_title);
  await headerAccount(page).click();

  await expect(shown(page, english.log_in_needed)).toBeVisible();
  await expect(announcement(page)).toContainText(english.log_in_needed);
});

test("SC-005 after a failed check, focus moves to the first wrong field", async ({ page }) => {
  await open(page, "/log-in", english.log_in_title);
  await logInButton(page).click();
  await expect(emailInput(page)).toBeFocused();
  await expect(emailInput(page)).toHaveAttribute("aria-invalid", "true");
  await expect(passwordInput(page)).toHaveAttribute("aria-invalid", "true");

  await emailInput(page).fill(newEmail());
  await expect(emailInput(page)).toHaveAttribute("aria-invalid", "false");
  await logInButton(page).click();
  await expect(passwordInput(page)).toBeFocused();
});

// ---------------------------------------------------------------------------------------------
// Only the keyboard

test("SC-005 the keyboard reaches every control of the login page in order, with a visible focus", async ({
  page,
}) => {
  // High enough that nothing scrolls between the two pictures of a control.
  await page.setViewportSize({ width: 1280, height: 1200 });
  await open(page, "/log-in", english.log_in_title);
  await expectTabOrder(page, [
    ["product name", bannerLink(page, productName())],
    ["account link", headerAccount(page)],
    ["email address", emailInput(page)],
    ["password", passwordInput(page)],
    ["show password button", button(page, english.show_password)],
    ["checkbox", stayBox(page)],
    ["button", logInButton(page)],
    ["reset link", link(page, english.log_in_forgot)],
    ["sign-up link", link(page, english.sign_up_link)],
  ]);
});

test("SC-005 the link of the message of a failed login comes before the form", async ({ page }) => {
  await page.setViewportSize({ width: 1280, height: 1200 });
  await open(page, "/log-in", english.log_in_title);
  await logInAndWait(page, { email: newEmail(), password: newPassword() });
  await expect(shown(page, english.error_invalid_credentials)).toBeVisible();

  await link(page, english.log_in_new_confirmation).focus();
  await page.keyboard.press("Tab");
  await expect(emailInput(page)).toBeFocused();
  await page.keyboard.press("Shift+Tab");
  await expect(link(page, english.log_in_new_confirmation)).toBeFocused();
  await page.keyboard.press("Shift+Tab");
  await expect(headerAccount(page)).toBeFocused();
});

test("SC-005 a player logs in and out with only the keyboard", async ({ page, browser }) => {
  const account = await sharedAccount(browser);
  await page.goto("/account", { waitUntil: "networkidle" });
  await tabTo(page, emailInput(page));
  await page.keyboard.type(account.email);
  await page.keyboard.press("Tab");
  await page.keyboard.type(account.password);
  await page.keyboard.press("Tab");
  await expect(button(page, english.show_password)).toBeFocused();
  await page.keyboard.press("Tab");
  await page.keyboard.press("Space");
  await expect(stayBox(page)).toBeChecked();
  await page.keyboard.press("Tab");
  await expect(logInButton(page)).toBeFocused();
  await page.keyboard.press("Enter");
  await expectAccountPage(page, account);

  await tabTo(page, logOutButton(page));
  await page.keyboard.press("Enter");
  await expectAddress(page, { path: "/" });
});

test("SC-005 the keyboard reaches every control of the account page in order, with a visible focus", async ({
  page,
  browser,
}) => {
  const account = await sharedAccount(browser);
  await page.setViewportSize({ width: 1280, height: 1200 });
  await logInToAccount(page, account);
  // A new page load, so that Tab starts at the top.
  await open(page, "/account", english.account_title);
  await expectTabOrder(page, [
    ["product name", bannerLink(page, productName())],
    ["account link", headerAccount(page)],
    ["log out button", logOutButton(page)],
  ]);
});

// ---------------------------------------------------------------------------------------------
// SC-005 and FR-017: every state, with axe, on a small screen and in the test language

type Check = (page: Page, state: string) => Promise<void>;

async function logInStates(page: Page, w: Words, check: Check): Promise<void> {
  await open(page, "/log-in", w.log_in_title);
  await check(page, "log in, empty");
  await open(page, "/log-in?next=%2Faccount", w.log_in_title);
  await expect(main(page).getByText(w.log_in_needed)).toBeVisible();
  await check(page, "log in, needed");
  await open(page, "/log-in?done=confirmed", w.log_in_title);
  await expect(main(page).getByText(w.log_in_confirmed)).toBeVisible();
  await check(page, "log in, confirmed");

  await logInButton(page, w).click();
  await expect(main(page).getByText(w.required).first()).toBeVisible();
  await check(page, "log in, empty fields");

  const email = newEmail();
  for (let attempt = 1; attempt <= 6; attempt++) {
    const answered = page.waitForResponse((one) => one.request().method() === "POST");
    await fillLogIn(page, { email, password: `wrong-password-${attempt}` }, { w });
    await logInButton(page, w).click();
    await answered;
    await expect(passwordInput(page, w)).toHaveValue("");
    if (attempt === 1) {
      await expect(main(page).getByText(w.error_invalid_credentials)).toBeVisible();
      await check(page, "log in, wrong details");
    }
  }
  await expect(main(page).getByText(w.error_login_locked)).toBeVisible();
  await check(page, "log in, locked");

  await open(page, "/log-in", w.log_in_title);
  await fillLogIn(page, { email: newEmail(), password: newPassword() }, { stay: true, w });
  const network = await holdForms(page);
  try {
    await logInButton(page, w).click();
    await expect(button(page, w.log_in_busy)).toBeVisible();
    await check(page, "log in, sending");
  } finally {
    network.release();
  }
  await expect(main(page).getByText(w.error_invalid_credentials)).toBeVisible();
  await page.unrouteAll({ behavior: "wait" });
}

async function accountStates(page: Page, w: Words, check: Check, account: Details): Promise<void> {
  await open(page, "/log-in", w.log_in_title);
  await logIn(page, account, { w });
  await expectAccountPage(page, account, w);
  await check(page, "account");

  await page.context().setOffline(true);
  await logOutButton(page, w).click();
  await expect(main(page).getByText(w.account_log_out_failed)).toBeVisible();
  await check(page, "account, log out failed");
  await page.context().setOffline(false);
}

/** An account whose address is too long for one line. */
const longAccount = (browser: Browser) => {
  const email = `a-very-long-name-of-a-player-${crypto.randomUUID()}@a-long-domain-name.test.example`;
  return createAccount(browser, newDetails(email));
};

test("SC-005 the login page: no accessibility errors, and every state fits 320 pixels", async ({
  page,
}) => {
  test.setTimeout(120_000);
  await logInStates(page, english, async (current, state) => {
    await test.step(state, async () => {
      await expectAccessible(current);
      await expectFitsSmallScreen(current, state);
    });
  });
});

test("SC-005 the account page: no accessibility errors, and every state fits 320 pixels", async ({
  page,
  browser,
}) => {
  test.setTimeout(120_000);
  await accountStates(
    page,
    english,
    async (current, state) => {
      await test.step(state, async () => {
        await expectAccessible(current);
        await expectFitsSmallScreen(current, state);
      });
    },
    await longAccount(browser),
  );
});

/** Settings and what the player typed stay as they are in every language. */
const inTestLanguage =
  (values: string[]): Check =>
  async (page, state) => {
    await test.step(state, async () => {
      await expectTranslated(page, state, [
        productName(),
        supportEmail(),
        productDomain(),
        ...values,
      ]);
      await expectFitsSmallScreen(page, state);
    });
  };

test("FR-017 the login page: every text is in the test language, also at 320 pixels", async ({
  page,
  context,
  baseURL,
}) => {
  test.setTimeout(120_000);
  await chooseTestLanguage(context, baseURL!);
  await logInStates(page, testWords(keys), inTestLanguage([]));
});

test("FR-017 the account page: every text is in the test language, also at 320 pixels", async ({
  page,
  context,
  baseURL,
  browser,
}) => {
  test.setTimeout(120_000);
  const account = await longAccount(browser);
  await chooseTestLanguage(context, baseURL!);
  await accountStates(
    page,
    testWords(keys),
    inTestLanguage([account.email, account.displayName]),
    account,
  );
});

test("FR-017 the texts of the login and account pages are in the translation files", () => {
  const source = translations("en");
  const changed = translations("en-XA");
  for (const [name, key] of Object.entries(keys)) {
    expect.soft(source[key], `${key} in en.json`).toBe(english[name as keyof Words]);
    expect.soft(changed[key], `${key} in en-XA.json`).toBeDefined();
  }
});

test("US2-AS8 FR-008 pointing at the header link 'Account' asks nothing of the private page", async ({
  page,
  browser,
}) => {
  // FR-008: only a request that needs a login is activity. A player whose pointer only passes over
  // the link has opened and used nothing, so the session must not be kept alive by it.
  const account = await sharedAccount(browser);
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
