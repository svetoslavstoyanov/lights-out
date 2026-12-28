import { type Browser, type BrowserContext, type Page } from "@playwright/test";
import {
  button,
  confirmWith,
  createAccount,
  type Details,
  errorTitle,
  expireLinks,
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
  text as signUpText,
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
import { emailsTo, linkTo, newEmail, waitForEmails } from "../support/mail.ts";
import { announcement, offlineUrl, productName, shown, supportEmail } from "../support/status.ts";

// User story 3 of specs/002-accounts, as a player meets it, with "Pages of user story 3" in
// plan.md. Every text comes from the message files by its key, so a change of wording changes no
// test. The browser cannot move the clock of the app, so the hour of a link is in the API tests.

test.describe.configure({ timeout: 60_000 });
// A control that is missing fails the test soon, and not only at the end of its time.
test.use({ actionTimeout: 10_000 });

// ---------------------------------------------------------------------------------------------
// The texts, by their message key

const keys = [
  "check_email_title",
  "confirm_email_ask_new",
  "confirm_email_failed_title",
  "confirm_email_new_busy",
  "error_field_invalid_email",
  "error_field_password_invalid_characters",
  "error_field_password_too_long",
  "error_field_password_too_short",
  "error_field_required",
  "error_field_too_common",
  "error_field_too_long",
  "error_invalid_credentials",
  "error_link_expired",
  "error_link_replaced",
  "error_login_locked",
  "error_page_connection_title",
  "error_service_unavailable",
  "error_validation_failed",
  "forgot_password_no_account",
  "forgot_password_sent",
  "forgot_password_submit",
  "forgot_password_text",
  "forgot_password_title",
  "form_email",
  "form_password",
  "form_password_hint",
  "form_show_password",
  "layout_account",
  "log_in_confirmed",
  "log_in_forgot",
  "log_in_link",
  "log_in_needed",
  "log_in_new_confirmation",
  "log_in_no_account",
  "log_in_reset",
  "log_in_submit",
  "log_in_title",
  "no_email_limit",
  "no_email_spam",
  "no_email_title",
  "reset_password_busy",
  "reset_password_link_unknown",
  "reset_password_link_used",
  "reset_password_new",
  "reset_password_submit",
  "reset_password_text",
  "reset_password_title",
  "sign_up_link",
  "account_title",
] as const;

type Words = Record<(typeof keys)[number], string>;

const source = translations("en");

/** The English texts. A test that needs a text which is not there says so. */
const english = Object.defineProperties(
  {},
  Object.fromEntries(
    keys.map((key) => [
      key,
      {
        enumerable: true,
        get: () => {
          expect(source[key], `${key} in en.json`).toBeDefined();
          return source[key];
        },
      },
    ]),
  ),
) as Words;

const inTestWords = () =>
  testWords(Object.fromEntries(keys.map((key) => [key, key])) as Record<keyof Words, string>);

/** The message of the limit of one connection, which has a form for one minute and for more. */
function tooManyMessage(language = "en"): RegExp {
  const message = translations(language).error_too_many_requests_minutes as unknown as {
    match: Record<string, string>;
  }[];
  const forms = Object.values(message[0].match).map((form) =>
    form
      .split("{minutes}")
      .map((part) => part.replaceAll(/[.*+?^${}()|[\]\\]/g, "\\$&"))
      .join("\\d+"),
  );
  return new RegExp(`^(?:${forms.join("|")})$`);
}

// ---------------------------------------------------------------------------------------------
// What a player finds

const emailInput = (page: Page, w = english) =>
  main(page).getByLabel(w.form_email, { exact: true });
const loginPassword = (page: Page, w = english) =>
  main(page).getByLabel(w.form_password, { exact: true });
const newPasswordInput = (page: Page, w = english) =>
  main(page).getByLabel(w.reset_password_new, { exact: true });
const sendButton = (page: Page, w = english) => button(page, w.forgot_password_submit);
const saveButton = (page: Page, w = english) => button(page, w.reset_password_submit);
const showButton = (page: Page, w = english) => button(page, w.form_show_password);
const sentMessage = (page: Page, w = english) => shown(page, w.forgot_password_sent);

const pathOf = (page: Page) => new URL(page.url()).pathname;

const expectAddress = (page: Page, expected: Record<string, string>) =>
  expect
    .poll(
      () => {
        const url = new URL(page.url());
        return { path: url.pathname, ...Object.fromEntries(url.searchParams) };
      },
      { message: "the address of the page" },
    )
    .toEqual(expected);

/** The paths of the links in the page's content, in their order. */
const mainLinks = (page: Page) =>
  main(page)
    .getByRole("link")
    .evaluateAll((all) => all.map((one) => (one as HTMLAnchorElement).pathname));

const openForgot = (page: Page, w = english, origin = "") =>
  open(page, `${origin}/forgot-password`, w.forgot_password_title);

/** Fills in the address on the page that is open and sends it. Returns the server's answer. */
async function sendForgot(page: Page, email: string, w = english) {
  await emailInput(page, w).fill(email);
  const [response] = await Promise.all([
    page.waitForResponse((one) => one.request().method() === "POST"),
    sendButton(page, w).click(),
  ]);
  return response;
}

async function askForReset(page: Page, email: string): Promise<void> {
  await openForgot(page);
  await sendForgot(page, email);
  await expect(sentMessage(page)).toBeVisible();
}

/** The emails to this address with the subject of this key, the newest first. */
async function emailsWith(address: string, subject: string, language = "en") {
  const wanted = translations(language)[subject];
  return (await emailsTo(address)).filter((email) => email.subject === wanted);
}

async function waitForEmail(address: string, subject: string, count = 1) {
  await expect
    .poll(async () => (await emailsWith(address, subject)).length, {
      message: `emails "${subject}" to ${address}`,
      timeout: 30_000,
    })
    .toBe(count);
  return (await emailsWith(address, subject))[0];
}

/** Runs `use` in another browser with its own connection, so the test's own limits stay as they are. */
async function inOtherBrowser<Result>(
  browser: Browser,
  use: (page: Page, context: BrowserContext) => Promise<Result>,
): Promise<Result> {
  const context = await browser.newContext({ extraHTTPHeaders: connectionHeaders() });
  try {
    return await use(await context.newPage(), context);
  } finally {
    await context.close();
  }
}

/** Asks for a reset and returns the link of the email. `count` is how many there are then. */
async function resetLinkFor(browser: Browser, email: string, count = 1): Promise<string> {
  await inOtherBrowser(browser, (page) => askForReset(page, email));
  const sent = await waitForEmail(email, "email_password_reset_subject", count);
  return linkTo(sent, "/reset-password");
}

const tokenOf = (resetLink: string) => new URL(resetLink).searchParams.get("token")!;

const openReset = (page: Page, resetLink: string, w = english) =>
  open(page, resetLink, w.reset_password_title);

/** Types a new password into the form that is open and sends it. */
async function save(page: Page, password: string, w = english): Promise<void> {
  await newPasswordInput(page, w).fill(password);
  await saveButton(page, w).click();
}

/** The reset is done: the login page says so, without logging in. */
async function expectDone(page: Page, w = english): Promise<void> {
  await expect(heading(page)).toHaveText(w.log_in_title);
  await expectAddress(page, { path: "/log-in", done: "reset" });
  await expect(shown(page, w.log_in_reset)).toBeVisible();
}

async function logIn(page: Page, email: string, password: string, w = english) {
  await emailInput(page, w).fill(email);
  await loginPassword(page, w).fill(password);
  const [response] = await Promise.all([
    page.waitForResponse((one) => one.request().method() === "POST"),
    button(page, w.log_in_submit).click(),
  ]);
  return response;
}

const hasSession = async (context: BrowserContext) =>
  (await context.cookies()).some((cookie) => cookie.name === "session");

type FailedLink = "used" | "replaced" | "expired" | "unknown";

/** A link that does not work: why, and the ways on (plan.md, "`/reset-password`"). */
async function expectFailedLink(page: Page, why: FailedLink, w = english): Promise<void> {
  await expect(heading(page)).toHaveText(w.confirm_email_failed_title);
  const reason = {
    used: w.reset_password_link_used,
    replaced: w.error_link_replaced,
    expired: w.error_link_expired,
    unknown: w.reset_password_link_unknown,
  }[why];
  await expect(shown(page, reason)).toBeVisible();
  await expect(page).toHaveTitle(pageTitle(w.confirm_email_failed_title));
  const askNew = [w.confirm_email_ask_new, "/forgot-password"];
  const ways = why === "used" ? [[w.log_in_link, "/log-in"], askNew] : [askNew];
  await expect(main(page).getByRole("link")).toHaveText(ways.map(([name]) => name));
  expect(await mainLinks(page), "where the links lead").toEqual(ways.map(([, path]) => path));
  await expect(main(page).locator("input, button")).toHaveCount(0);
}

/** New passwords that the form refuses, with the key of what it says at the field. */
const refusedPasswords = [
  ["empty", "", "error_field_required"],
  ["too short", "elevenchars", "error_field_password_too_short"],
  ["too long", "x".repeat(129), "error_field_password_too_long"],
  ["other letters", "ééééééééééééé", "error_field_password_invalid_characters"],
  // Only the server knows the list of common passwords.
  ["too common", "1q2w3e4r5t6y", "error_field_too_common"],
] as const;

// ---------------------------------------------------------------------------------------------
// The scenarios, each with and without JavaScript

for (const javaScript of [true, false]) {
  test.describe(javaScript ? "with JavaScript" : "without JavaScript", () => {
    test.use({ javaScriptEnabled: javaScript });

    test("US3-AS1 the page to ask for a reset has its field and texts", async ({ page }) => {
      const response = await openForgot(page);
      expect(response.headers()["cache-control"]).toContain("no-store");
      await expect(page).toHaveTitle(pageTitle(english.forgot_password_title));
      await expect(shown(page, english.forgot_password_text)).toBeVisible();
      await expect(emailInput(page)).toHaveAttribute("type", "email");
      await expect(emailInput(page)).toHaveAttribute("autocomplete", "email");
      await expect(emailInput(page)).toHaveAttribute("required", "");
      await expect(emailInput(page)).toHaveAccessibleDescription("");
      await expect(main(page).locator("input:not([type=hidden])")).toHaveCount(1);
      await expect(sendButton(page)).toBeVisible();
      await expect(main(page).getByRole("link")).toHaveCount(0);
      await expect(sentMessage(page)).toHaveCount(0);
    });

    test("US3-AS1 after sending, the page says what happens and keeps the address", async ({
      page,
    }) => {
      const email = newEmail();
      await openForgot(page);
      const response = await sendForgot(page, email);

      expect(response.status()).toBe(200);
      expect(response.headers()["cache-control"]).toContain("no-store");
      await expect(sentMessage(page)).toBeVisible();
      await expect(page).toHaveTitle(pageTitle(english.check_email_title));
      await expect(heading(page)).toHaveText(english.forgot_password_title);
      expect(pathOf(page)).toBe("/forgot-password");
      await expect(emailInput(page)).toHaveValue(email);
      await expect(sendButton(page)).toBeVisible();
      await expect(
        main(page).getByRole("heading", { level: 2, name: english.no_email_title }),
      ).toBeVisible();
      await expect(main(page).getByRole("listitem")).toHaveText([
        english.no_email_spam,
        english.no_email_limit,
        `${english.forgot_password_no_account} ${english.sign_up_link}`,
      ]);
      await link(page, english.sign_up_link).click();
      await expect(heading(page)).toHaveText(signUpText.signUpTitle);
    });

    test("US3-AS1 US3-AS4 SC-004 a confirmed, an unconfirmed, a locked and an unknown address get the same page", async ({
      page,
      browser,
    }) => {
      const confirmed = await createAccount(browser);
      const unconfirmed = newDetails();
      await signUp(page, unconfirmed);
      const locked = newEmail();
      await open(page, "/log-in", english.log_in_title);
      for (let attempt = 1; attempt <= 6; attempt++) {
        await logIn(page, locked, `wrong-password-${attempt}`);
      }
      await expect(shown(page, english.error_login_locked)).toBeVisible();

      const seen: unknown[] = [];
      for (const email of [confirmed.email, unconfirmed.email, newEmail(), locked]) {
        await openForgot(page);
        const response = await sendForgot(page, email);
        await expect(sentMessage(page)).toBeVisible();
        seen.push({
          status: response.status(),
          title: await page.title(),
          text: await main(page).innerText(),
          links: await mainLinks(page),
        });
      }
      expect(seen[1], "an unconfirmed account").toEqual(seen[0]);
      expect(seen[2], "an unknown address").toEqual(seen[0]);
      expect(seen[3], "a locked address").toEqual(seen[0]);
    });

    test("US3-AS4 only a confirmed account gets a reset link, and an unconfirmed one stays as it was", async ({
      page,
      browser,
    }) => {
      const unconfirmed = newDetails();
      const confirmationLink = await signUpForLink(page, unconfirmed);
      const confirmed = await createAccount(browser);
      const unknown = newEmail();

      // The unknown address first, so that its email would have been sent before the others.
      for (const email of [unknown, unconfirmed.email, confirmed.email]) {
        await askForReset(page, email);
      }
      const finish = await waitForEmail(unconfirmed.email, "email_finish_sign_up_subject");
      linkTo(finish, "/sign-up");
      expect(finish.text).not.toContain("/reset-password");
      const reset = await waitForEmail(confirmed.email, "email_password_reset_subject");
      linkTo(reset, "/reset-password");
      expect(await emailsTo(unknown), "emails to an unknown address").toEqual([]);

      await open(page, confirmationLink, signUpText.confirmTitle);
      await confirmWith(page, unconfirmed.password);
      await expect(shown(page, english.log_in_confirmed)).toBeVisible();
    });

    test("US3-AS2 US3-AS3 a player who forgot the password sets a new one and is told by email", async ({
      page,
      context,
      browser,
    }) => {
      const account = await createAccount(browser);
      await open(page, "/log-in", english.log_in_title);
      await link(page, english.log_in_forgot).click();
      await expect(heading(page)).toHaveText(english.forgot_password_title);
      await sendForgot(page, account.email);
      await expect(sentMessage(page)).toBeVisible();
      const sent = await waitForEmail(account.email, "email_password_reset_subject");
      await openReset(page, linkTo(sent, "/reset-password"));
      expect(
        await emailsWith(account.email, "email_password_changed_subject"),
        "no notice before the password changed",
      ).toEqual([]);

      const password = newPassword();
      await save(page, password);
      await expectDone(page);
      if (javaScript) await expect(announcement(page)).toContainText(english.log_in_reset);
      expect(await hasSession(context), "not logged in by the reset").toBe(false);
      await expect(emailInput(page)).toHaveValue("");

      const notice = await waitForEmail(account.email, "email_password_changed_subject");
      linkTo(notice, "/forgot-password");
      expect(notice.text).not.toContain(password);

      await logIn(page, account.email, account.password);
      await expect(shown(page, english.error_invalid_credentials)).toBeVisible();
      await expect(shown(page, english.log_in_reset)).toHaveCount(0);
      await logIn(page, account.email, password);
      await expect(heading(page)).toHaveText(english.account_title);
    });

    test("US3-AS2 after a reset, neither the Account link nor the back button shows the account", async ({
      page,
      browser,
    }) => {
      const account = await createAccount(browser);
      await open(page, "/log-in", english.log_in_title);
      await logIn(page, account.email, account.password);
      await expect(heading(page)).toHaveText(english.account_title);
      // The link of the email opens in the tab that showed the account.
      await openReset(page, await resetLinkFor(browser, account.email));
      await save(page, newPassword());
      await expectDone(page);

      // Back over the reset page and the login, to where the account was shown.
      await expect(async () => {
        // The browser can refuse to show an earlier answer to a form again, which is as good.
        await page.goBack({ waitUntil: "networkidle" }).catch(() => {});
        await expect(page.locator("body")).not.toContainText(account.email, { timeout: 500 });
        await expectAddress(page, { path: "/log-in", next: "/account" });
      }).toPass({ timeout: 15_000 });
      await expect(page.locator("body")).not.toContainText(account.email);

      await bannerLink(page, english.layout_account).click();
      await expectAddress(page, { path: "/log-in", next: "/account" });
      await expect(page.locator("body")).not.toContainText(account.email);
    });

    test("US3-AS2 a reset logs the player out everywhere, also in a second browser", async ({
      page,
      browser,
    }) => {
      const account = await createAccount(browser);
      await inOtherBrowser(browser, async (second, secondContext) => {
        for (const one of [page, second]) {
          await open(one, "/log-in", english.log_in_title);
          await logIn(one, account.email, account.password);
          await expect(heading(one)).toHaveText(english.account_title);
        }
        expect(await hasSession(secondContext)).toBe(true);

        await openReset(page, await resetLinkFor(browser, account.email));
        await save(page, newPassword());
        await expectDone(page);

        for (const one of [second, page]) {
          await one.goto("/account", { waitUntil: "networkidle" });
          await expectAddress(one, { path: "/log-in", next: "/account" });
          await expect(one.locator("body")).not.toContainText(account.email);
        }
      });
    });

    test("US3-AS2 the locked message leads to the reset, which ends the lock", async ({
      page,
      browser,
    }) => {
      const account = await createAccount(browser);
      await open(page, "/log-in", english.log_in_title);
      for (let attempt = 1; attempt <= 6; attempt++) {
        await logIn(page, account.email, `wrong-password-${attempt}`);
      }
      await expect(shown(page, english.error_login_locked)).toBeVisible();
      await expect(main(page).getByRole("link")).toHaveText([
        english.forgot_password_title,
        english.log_in_forgot,
        english.sign_up_link,
      ]);

      await link(page, english.forgot_password_title).click();
      await expect(heading(page)).toHaveText(english.forgot_password_title);
      await sendForgot(page, account.email);
      const sent = await waitForEmail(account.email, "email_password_reset_subject");
      await openReset(page, linkTo(sent, "/reset-password"));
      const password = newPassword();
      await save(page, password);
      await expectDone(page);

      await logIn(page, account.email, password);
      await expect(heading(page)).toHaveText(english.account_title);
    });

    test("US3-AS2 the page of a reset link has its field, hint and texts, and opening it uses nothing", async ({
      page,
      browser,
    }) => {
      const account = await createAccount(browser);
      const resetLink = await resetLinkFor(browser, account.email);
      // As an email program opens a link on its own (spec.md, edge cases).
      for (let time = 0; time < 2; time++) {
        expect((await page.request.get(resetLink)).status()).toBe(200);
      }

      const response = await openReset(page, resetLink);
      expect(response.headers()["cache-control"]).toContain("no-store");
      await expect(page).toHaveTitle(pageTitle(english.reset_password_title));
      await expect(shown(page, english.reset_password_text)).toBeVisible();
      const input = newPasswordInput(page);
      await expect(input).toHaveAttribute("type", "password");
      await expect(input).toHaveAttribute("autocomplete", "new-password");
      await expect(input).toHaveAttribute("required", "");
      await expect(input).toHaveValue("");
      await expect(input).toHaveAccessibleDescription(english.form_password_hint);
      await expect(main(page).locator("input:not([type=hidden])")).toHaveCount(1);
      await expect(showButton(page)).toHaveCount(javaScript ? 1 : 0);
      await expect(saveButton(page)).toBeVisible();

      await save(page, newPassword());
      await expectDone(page);
    });

    test("US3-AS2 a refused new password is named at the field, and the link still works", async ({
      page,
      browser,
    }) => {
      const account = await createAccount(browser);
      const resetLink = await resetLinkFor(browser, account.email);
      const written: string[] = [];
      page.on("console", (message) => written.push(message.text()));
      await openReset(page, resetLink);
      const sent = sentForms(page);

      for (const [name, password, message] of refusedPasswords) {
        await test.step(name, async () => {
          const before = sent.length;
          await save(page, password);
          await expect(newPasswordInput(page)).toHaveAccessibleDescription(
            `${english.form_password_hint} ${english[message]}`,
          );
          await expect(newPasswordInput(page)).toHaveAttribute("aria-invalid", "true");
          await expect(shown(page, english.error_validation_failed)).toBeVisible();
          await expect(page).toHaveTitle(errorTitle(english.reset_password_title));
          await expect(heading(page)).toHaveText(english.reset_password_title);

          // With JavaScript, only the server's list makes a request.
          const sentIt = !javaScript || name === "too common";
          if (javaScript) expect(sent.length - before, "forms that were sent").toBe(Number(sentIt));
          await expect(newPasswordInput(page)).toHaveValue(sentIt ? "" : password);
          const content = await page.content();
          if (password) expect(content).not.toContain(password);
          expect(content).not.toContain(tokenOf(resetLink));
        });
      }
      for (const one of [tokenOf(resetLink), "1q2w3e4r5t6y"]) {
        expect(written.join("\n"), "what the browser wrote down").not.toContain(one);
      }

      const password = newPassword();
      await save(page, password);
      await expectDone(page);
      await open(page, "/log-in", english.log_in_title);
      await logIn(page, account.email, password);
      await expect(heading(page)).toHaveText(english.account_title);
    });

    test("US3-AS2 a used link says so and cannot set another password", async ({
      page,
      browser,
    }) => {
      const account = await createAccount(browser);
      const resetLink = await resetLinkFor(browser, account.email);
      await openReset(page, resetLink);
      await save(page, newPassword());
      await expectDone(page);

      await page.goto(resetLink, { waitUntil: "networkidle" });
      await expectFailedLink(page, "used");
    });

    test("US3-AS2 only the newest link works, and an old one is replaced", async ({
      page,
      browser,
    }) => {
      const account = await createAccount(browser);
      const older = await resetLinkFor(browser, account.email, 1);
      const newer = await resetLinkFor(browser, account.email, 2);

      // The older link is marked only after the newer email has been accepted.
      await expect(async () => {
        await page.goto(older, { waitUntil: "networkidle" });
        await expect(heading(page)).toHaveText(english.confirm_email_failed_title, {
          timeout: 500,
        });
      }).toPass({ timeout: 10_000 });
      await expectFailedLink(page, "replaced");
      await openReset(page, newer);
    });

    test("US3-AS2 an expired link says so", async ({ page, browser }) => {
      const account = await createAccount(browser);
      const resetLink = await resetLinkFor(browser, account.email);
      expireLinks(account.email);

      await page.goto(resetLink, { waitUntil: "networkidle" });
      await expectFailedLink(page, "expired");
    });

    test("US3-AS2 an unknown, missing or too long token, or one for another purpose, is an unknown link", async ({
      page,
    }) => {
      const details = newDetails();
      const confirmation = tokenOf(await signUpForLink(page, details));
      for (const [name, query] of [
        ["no token", ""],
        ["an empty token", "?token="],
        ["a made-up token", "?token=a-made-up-link"],
        ["a very long token", `?token=${"a".repeat(2000)}`],
        ["the token of a confirmation link", `?token=${confirmation}`],
      ]) {
        await test.step(name, async () => {
          const response = (await page.goto(`/reset-password${query}`))!;
          expect(response.status()).toBe(200);
          expect(response.headers()["cache-control"]).toContain("no-store");
          await expectFailedLink(page, "unknown");
        });
      }
    });

    test("US3-AS2 a link that is used while the page is open shows why after sending", async ({
      page,
      browser,
    }) => {
      const account = await createAccount(browser);
      const resetLink = await resetLinkFor(browser, account.email);
      await openReset(page, resetLink);
      await inOtherBrowser(browser, async (other) => {
        await openReset(other, resetLink);
        await save(other, newPassword());
        await expectDone(other);
      });

      const password = newPassword();
      await save(page, password);
      await expectFailedLink(page, "used");
      if (javaScript) await expect(heading(page)).toBeFocused();
      expect(await page.content()).not.toContain(password);
    });

    test("US3-AS2 a link that is replaced while the page is open shows why after sending", async ({
      page,
      browser,
    }) => {
      const account = await createAccount(browser);
      const older = await resetLinkFor(browser, account.email, 1);
      await openReset(page, older);
      await resetLinkFor(browser, account.email, 2);
      await inOtherBrowser(browser, async (other) => {
        await expect(async () => {
          await other.goto(older, { waitUntil: "networkidle" });
          await expect(heading(other)).toHaveText(english.confirm_email_failed_title, {
            timeout: 500,
          });
        }).toPass({ timeout: 10_000 });
      });

      await save(page, newPassword());
      await expectFailedLink(page, "replaced");
      if (javaScript) await expect(heading(page)).toBeFocused();
    });

    test("US3-AS2 a link that expires while the page is open shows why after sending", async ({
      page,
      browser,
    }) => {
      const account = await createAccount(browser);
      await openReset(page, await resetLinkFor(browser, account.email));
      expireLinks(account.email);

      await save(page, newPassword());
      await expectFailedLink(page, "expired");
      if (javaScript) await expect(heading(page)).toBeFocused();
    });

    test("US3-AS2 a link that the API no longer knows shows why after sending", async ({
      page,
      browser,
    }) => {
      const account = await createAccount(browser);
      await openReset(page, await resetLinkFor(browser, account.email));
      // As if the link had been deleted while the page was open.
      await page.route("**/reset-password**", (route) => {
        if (route.request().method() !== "POST") return route.fallback();
        const url = new URL(route.request().url());
        url.searchParams.set("token", "a-link-that-is-gone");
        return route.continue({ url: url.href });
      });

      await save(page, newPassword());
      await expectFailedLink(page, "unknown");
      if (javaScript) await expect(heading(page)).toBeFocused();
    });

    test("US3-AS1 a missing or wrong address is shown at its field", async ({ page }) => {
      await openForgot(page);
      const sent = sentForms(page);
      for (const [value, message] of [
        ["", "error_field_required"],
        ["name.example", "error_field_invalid_email"],
        [`${"a".repeat(250)}@test.example`, "error_field_too_long"],
      ] as const) {
        await test.step(message, async () => {
          await emailInput(page).fill(value);
          await sendButton(page).click();
          await expect(emailInput(page)).toHaveAccessibleDescription(english[message]);
          await expect(shown(page, english.error_validation_failed)).toBeVisible();
          await expect(page).toHaveTitle(errorTitle(english.forgot_password_title));
          await expect(emailInput(page)).toHaveValue(value);
          await expect(sentMessage(page)).toHaveCount(0);
        });
      }
      // With JavaScript, the browser finds these problems and sends nothing.
      expect(sent).toHaveLength(javaScript ? 0 : 3);
    });

    test("US3-AS1 after 10 requests from one connection, the page says when to try again", async ({
      page,
      baseURL,
    }) => {
      await openForgot(page);
      for (let sent = 0; sent < 10; sent++) {
        const response = await page.request.post("/forgot-password", {
          form: { email: newEmail() },
          headers: { origin: baseURL!, accept: "text/html" },
        });
        expect(response.status(), `request ${sent + 1}`).toBe(200);
      }
      const email = newEmail();
      const response = await sendForgot(page, email);

      await expect(main(page).getByText(tooManyMessage())).toBeVisible();
      if (!javaScript) expect(response.status()).toBe(429);
      await expect(page).toHaveTitle(errorTitle(english.forgot_password_title));
      await expect(emailInput(page)).toHaveValue(email);
      await expect(sentMessage(page)).toHaveCount(0);
    });

    test("US3-AS1 after 3 reset emails to one address, the page stays the same and the newest link works", async ({
      page,
      browser,
    }) => {
      const account = await createAccount(browser);
      let newest = "";
      for (let count = 1; count <= 3; count++) {
        await askForReset(page, account.email);
        const sent = await waitForEmail(account.email, "email_password_reset_subject", count);
        newest = linkTo(sent, "/reset-password");
      }
      await askForReset(page, account.email);
      // A later email, after which a fourth one would have arrived.
      const other = await createAccount(browser);
      await askForReset(page, other.email);
      await waitForEmail(other.email, "email_password_reset_subject");
      expect(await emailsWith(account.email, "email_password_reset_subject")).toHaveLength(3);

      await openReset(page, newest);
      await save(page, newPassword());
      await expectDone(page);
    });

    test("US3-AS1 when the service cannot be reached, the address stays", async ({ page }) => {
      const email = newEmail();
      await openForgot(page, english, offlineUrl());
      await sendForgot(page, email);

      await expect(shown(page, english.error_service_unavailable)).toBeVisible();
      await expect(page).toHaveTitle(errorTitle(english.forgot_password_title));
      await expect(emailInput(page)).toHaveValue(email);
      await expect(sentMessage(page)).toHaveCount(0);
      await expect(main(page).getByRole("listitem")).toHaveCount(0);
    });

    test("US3-AS2 when the service cannot be reached, a reset link opens the error page", async ({
      page,
    }) => {
      await page.goto(`${offlineUrl()}/reset-password?token=any-link`);
      await expect(heading(page)).toHaveText(english.error_page_connection_title);
      await expect(main(page).locator("input")).toHaveCount(0);
    });

    test("US3-AS2 when the service fails while saving, the form stays without the password", async ({
      page,
      browser,
    }) => {
      const account = await createAccount(browser);
      const resetLink = await resetLinkFor(browser, account.email);
      await openReset(page, resetLink);
      // The form goes to the second web server, whose API has nothing listening.
      await page.route("**/reset-password**", async (route) => {
        const request = route.request();
        if (request.method() !== "POST") return route.fallback();
        const url = new URL(request.url());
        const origin = offlineUrl();
        const response = await route.fetch({
          url: `${origin}${url.pathname}${url.search}`,
          headers: { ...(await request.allHeaders()), origin, host: new URL(origin).host },
          maxRedirects: 0,
        });
        await route.fulfill({ response });
      });

      const password = newPassword();
      await save(page, password);
      await expect(shown(page, english.error_service_unavailable)).toBeVisible();
      await expect(page).toHaveTitle(errorTitle(english.reset_password_title));
      await expect(newPasswordInput(page)).toHaveValue("");
      const content = await page.content();
      expect(content).not.toContain(password);
      expect(content).not.toContain(tokenOf(resetLink));
      if (javaScript) {
        // Only the message explains this, so focus stays on the button that was pressed.
        await expect(saveButton(page)).toBeFocused();
        await expect(announcement(page)).toContainText(english.error_service_unavailable);
      }

      await page.unrouteAll({ behavior: "wait" });
      await save(page, password);
      await expectDone(page);
    });

    test("US3-AS2 a player who is logged in sees the same pages", async ({ page, browser }) => {
      const account = await createAccount(browser);
      await open(page, "/log-in", english.log_in_title);
      await logIn(page, account.email, account.password);
      await expect(heading(page)).toHaveText(english.account_title);

      await openForgot(page);
      await expect(sendButton(page)).toBeVisible();
      await openReset(page, await resetLinkFor(browser, account.email));
      await expect(newPasswordInput(page)).toBeVisible();
    });

    test("US3-AS2 the login page always has the link to a reset, above the line to sign up", async ({
      page,
    }) => {
      await open(page, "/log-in", english.log_in_title);
      await expect(main(page).getByRole("link")).toHaveText([
        english.log_in_forgot,
        english.sign_up_link,
      ]);
      expect(await mainLinks(page)).toEqual(["/forgot-password", "/sign-up"]);
      const submit = (await button(page, english.log_in_submit).boundingBox())!;
      const forgot = (await link(page, english.log_in_forgot).boundingBox())!;
      const signUpLine = (await main(page)
        .locator("p")
        .filter({ hasText: english.log_in_no_account })
        .boundingBox())!;
      expect(forgot.y, "below the button").toBeGreaterThanOrEqual(submit.y + submit.height);
      expect(signUpLine.y, "above the line to sign up").toBeGreaterThanOrEqual(
        forgot.y + forgot.height,
      );

      await logIn(page, newEmail(), newPassword());
      await expect(shown(page, english.error_invalid_credentials)).toBeVisible();
      await expect(main(page).getByRole("link")).toHaveText([
        english.log_in_new_confirmation,
        english.log_in_forgot,
        english.sign_up_link,
      ]);
      await link(page, english.log_in_forgot).click();
      await expect(heading(page)).toHaveText(english.forgot_password_title);
    });

    test("US3-AS2 only one message of arrival shows, and `done` wins over `next`", async ({
      page,
    }) => {
      const all = () => [english.log_in_reset, english.log_in_confirmed, english.log_in_needed];
      for (const [query, expected] of [
        ["done=reset", "log_in_reset"],
        ["done=reset&next=%2Faccount", "log_in_reset"],
        ["done=confirmed&next=%2Faccount", "log_in_confirmed"],
        ["done=other&next=%2Faccount", "log_in_needed"],
        ["done=other", undefined],
      ] as const) {
        await test.step(query, async () => {
          await open(page, `/log-in?${query}`, english.log_in_title);
          for (const message of all()) {
            await expect(shown(page, message)).toHaveCount(
              expected && message === english[expected] ? 1 : 0,
            );
          }
        });
      }

      // The first try takes the message away, and `done` stays in the address.
      await open(page, "/log-in?done=reset", english.log_in_title);
      await logIn(page, newEmail(), newPassword());
      await expect(shown(page, english.error_invalid_credentials)).toBeVisible();
      await expect(shown(page, english.log_in_reset)).toHaveCount(0);
      expect(new URL(page.url()).searchParams.get("done")).toBe("reset");
    });
  });
}

// ---------------------------------------------------------------------------------------------
// The language of the emails

/** The whole text of an email in this language, as plan.md builds it: the text and the footer. */
function emailText(language: string, key: string, values: Record<string, string> = {}): string {
  const all = {
    productName: productName(),
    productDomain: productDomain(),
    supportEmail: supportEmail(),
    ...values,
  };
  const texts = translations(language);
  return Object.entries(all).reduce(
    (text, [name, value]) => text.replaceAll(`{${name}}`, value),
    `${texts[key]}\n\n${texts.email_footer}`,
  );
}

/** Waits for the one email in the test language with this subject, and returns it. */
async function emailInTestLanguage(address: string, subject: string) {
  await expect
    .poll(async () => (await emailsWith(address, subject, "en-XA")).length, {
      message: `the email "${subject}" in en-XA to ${address}`,
      timeout: 30_000,
    })
    .toBe(1);
  const [email] = await emailsWith(address, subject, "en-XA");
  return { ...email, text: email.text.replaceAll("\r\n", "\n").trim() };
}

/** Signs up on the pages of the test language, so that the account has that language. */
async function signUpInTestLanguage(page: Page, details: Details): Promise<void> {
  const w = testWords({
    title: "sign_up_title",
    email: "form_email",
    password: "form_password",
    name: "sign_up_display_name",
    submit: "sign_up_submit",
    sent: "check_email_title",
  });
  await open(page, "/sign-up", w.title);
  await main(page).getByLabel(w.email, { exact: true }).fill(details.email);
  await main(page).getByLabel(w.password, { exact: true }).fill(details.password);
  await main(page).getByLabel(w.name, { exact: true }).fill(details.displayName);
  for (const box of await main(page).getByRole("checkbox").all()) await box.check();
  await button(page, w.submit).click();
  await expect(heading(page)).toHaveText(w.sent);
}

test("FR-017 the three reset emails are in the language of the account, not of the page that asked", async ({
  page,
  browser,
  baseURL,
}) => {
  const confirmed = newDetails();
  const unconfirmed = newDetails();
  await inOtherBrowser(browser, async (other, context) => {
    await chooseTestLanguage(context, baseURL!);
    await signUpInTestLanguage(other, unconfirmed);
    await signUpInTestLanguage(other, confirmed);
    const [confirmation] = await waitForEmails(confirmed.email);
    await other.goto(linkTo(confirmation, "/confirm-email"), { waitUntil: "networkidle" });
    const w = testWords({
      password: "form_password",
      confirm: "confirm_email_submit",
      done: "log_in_confirmed",
    });
    await main(other).getByLabel(w.password, { exact: true }).fill(confirmed.password);
    await button(other, w.confirm).click();
    await expect(shown(other, w.done)).toBeVisible();
  });
  // From here on, every page is in English.
  await askForReset(page, unconfirmed.email);
  const finish = await emailInTestLanguage(unconfirmed.email, "email_finish_sign_up_subject");
  expect(finish.text).toBe(
    emailText("en-XA", "email_finish_sign_up_text", { signUpLink: linkTo(finish, "/sign-up") }),
  );

  await askForReset(page, confirmed.email);
  const reset = await emailInTestLanguage(confirmed.email, "email_password_reset_subject");
  const resetLink = linkTo(reset, "/reset-password");
  expect(reset.text).toBe(emailText("en-XA", "email_password_reset_text", { link: resetLink }));

  await openReset(page, resetLink);
  await save(page, newPassword());
  await expectDone(page);
  const notice = await emailInTestLanguage(confirmed.email, "email_password_changed_subject");
  expect(notice.text).toBe(
    emailText("en-XA", "email_password_changed_text", {
      resetLink: linkTo(notice, "/forgot-password"),
    }),
  );

  // The other way round: an English account that asks from a page in the test language.
  const englishAccount = await createAccount(browser);
  await inOtherBrowser(browser, async (other, context) => {
    await chooseTestLanguage(context, baseURL!);
    const w = testWords({
      title: "forgot_password_title",
      email: "form_email",
      submit: "forgot_password_submit",
      sent: "forgot_password_sent",
    });
    await open(other, "/forgot-password", w.title);
    await main(other).getByLabel(w.email, { exact: true }).fill(englishAccount.email);
    await button(other, w.submit).click();
    await expect(shown(other, w.sent)).toBeVisible();
  });
  const sent = await waitForEmail(englishAccount.email, "email_password_reset_subject");
  expect(sent.text.replaceAll("\r\n", "\n").trim()).toBe(
    emailText("en", "email_password_reset_text", { link: linkTo(sent, "/reset-password") }),
  );
});

// ---------------------------------------------------------------------------------------------
// Sending, failures and focus, with JavaScript

test("US3-AS1 what was typed before the scripts had loaded is kept and sent", async ({ page }) => {
  const email = newEmail();
  const release = await openWithoutScriptsYet(page, "/forgot-password");
  await emailInput(page).fill(email);
  release();
  await page.waitForLoadState("networkidle");
  await expect(emailInput(page)).toHaveValue(email);
  await sendButton(page).click();
  await expect(sentMessage(page)).toBeVisible();
});

test("US3-AS2 a new password typed before the scripts had loaded is kept and sent", async ({
  page,
  browser,
}) => {
  const account = await createAccount(browser);
  const resetLink = await resetLinkFor(browser, account.email);
  const release = await openWithoutScriptsYet(page, resetLink);
  const password = newPassword();
  await newPasswordInput(page).fill(password);
  await expect(showButton(page), "the page has not started yet").toHaveCount(0);
  release();
  await expect(showButton(page)).toBeVisible();
  await expect(newPasswordInput(page)).toHaveValue(password);
  await saveButton(page).click();
  await expectDone(page);
});

test("US3-AS1 a lost connection keeps the address and takes away what was said before", async ({
  page,
  context,
}) => {
  const email = newEmail();
  await askForReset(page, email);
  await context.setOffline(true);
  await sendButton(page).click();

  await expect(shown(page, english.error_service_unavailable)).toBeVisible();
  await expect(sentMessage(page)).toHaveCount(0);
  await expect(main(page).getByRole("listitem")).toHaveCount(0);
  await expect(page).toHaveTitle(errorTitle(english.forgot_password_title));
  await expect(emailInput(page)).toHaveValue(email);
  await expect(announcement(page)).toContainText(english.error_service_unavailable);

  await context.setOffline(false);
  await sendButton(page).click();
  await expect(sentMessage(page)).toBeVisible();
});

test("US3-AS2 a lost connection keeps the new password, which can then be saved", async ({
  page,
  context,
  browser,
}) => {
  const account = await createAccount(browser);
  await openReset(page, await resetLinkFor(browser, account.email));
  const password = newPassword();
  await context.setOffline(true);
  await save(page, password);

  await expect(shown(page, english.error_service_unavailable)).toBeVisible();
  await expect(page).toHaveTitle(errorTitle(english.reset_password_title));
  await expect(newPasswordInput(page)).toHaveValue(password);

  await context.setOffline(false);
  await saveButton(page).click();
  await expectDone(page);
});

test("US3-AS1 while the request is sent, nothing can be changed or sent twice", async ({
  page,
}) => {
  await askForReset(page, newEmail());
  const network = await holdForms(page);
  try {
    await emailInput(page).press("Enter");
    const busy = button(page, english.confirm_email_new_busy);
    await expect(busy).toHaveAttribute("aria-disabled", "true");
    await expect(busy).not.toHaveAttribute("disabled");
    await expect(announcement(page)).toHaveText(english.confirm_email_new_busy);
    await expect(emailInput(page)).toHaveAttribute("readonly");
    await expect(emailInput(page)).toBeFocused();
    // What was said about the last request does not belong to this one.
    await expect(sentMessage(page)).toHaveCount(0);
    await expect(main(page).getByRole("listitem")).toHaveCount(0);
    await emailInput(page).press("Enter");
    await busy.click({ force: true });
    await page.waitForTimeout(500);
    expect(network.sent, "forms that were sent").toHaveLength(1);
  } finally {
    network.release();
  }
  await expect(sentMessage(page)).toBeVisible();
});

test("US3-AS2 while the password is saved, nothing can be changed or sent twice", async ({
  page,
  browser,
}) => {
  const account = await createAccount(browser);
  await openReset(page, await resetLinkFor(browser, account.email));
  await newPasswordInput(page).fill(newPassword());
  await showButton(page).click();
  const network = await holdForms(page);
  try {
    await newPasswordInput(page).press("Enter");
    const busy = button(page, english.reset_password_busy);
    await expect(busy).toHaveAttribute("aria-disabled", "true");
    await expect(busy).not.toHaveAttribute("disabled");
    await expect(announcement(page)).toHaveText(english.reset_password_busy);
    await expect(newPasswordInput(page)).toHaveAttribute("readonly");
    await expect(newPasswordInput(page)).toHaveAttribute("type", "password");
    await expect(newPasswordInput(page)).toBeFocused();
    await newPasswordInput(page).press("Enter");
    await busy.click({ force: true });
    await page.waitForTimeout(500);
    expect(network.sent, "forms that were sent").toHaveLength(1);
  } finally {
    network.release();
  }
  await expectDone(page);
});

test("SC-005 the request form moves focus to a wrong field and announces that it has sent", async ({
  page,
}) => {
  await openForgot(page);
  await sendButton(page).click();
  await expect(emailInput(page)).toBeFocused();
  await expect(emailInput(page)).toHaveAttribute("aria-invalid", "true");

  await emailInput(page).fill(newEmail());
  await expect(emailInput(page)).toHaveAttribute("aria-invalid", "false");
  await emailInput(page).press("Enter");
  await expect(announcement(page)).toContainText(english.forgot_password_sent);
  await expect(emailInput(page)).toBeFocused();
});

test("SC-005 a refused new password moves focus to the field", async ({ page, browser }) => {
  const account = await createAccount(browser);
  await openReset(page, await resetLinkFor(browser, account.email));
  await saveButton(page).click();
  await expect(newPasswordInput(page)).toBeFocused();

  // Refused by the server.
  await newPasswordInput(page).fill("1q2w3e4r5t6y");
  await saveButton(page).click();
  await expect(shown(page, english.error_field_too_common)).toBeVisible();
  await expect(newPasswordInput(page)).toBeFocused();
});

// ---------------------------------------------------------------------------------------------
// Only the keyboard

test("SC-005 the keyboard reaches every control of the request page in order, with a visible focus", async ({
  page,
}) => {
  await page.setViewportSize({ width: 1280, height: 1200 });
  await openForgot(page);
  await expectTabOrder(page, [
    ["product name", bannerLink(page, productName())],
    ["account link", bannerLink(page, english.layout_account)],
    ["email address", emailInput(page)],
    ["button", sendButton(page)],
  ]);
});

test("SC-005 the keyboard reaches every control of the reset page in order, with a visible focus", async ({
  page,
  browser,
}) => {
  const account = await createAccount(browser);
  const resetLink = await resetLinkFor(browser, account.email);
  await page.setViewportSize({ width: 1280, height: 1200 });
  await openReset(page, resetLink);
  await expectTabOrder(page, [
    ["product name", bannerLink(page, productName())],
    ["account link", bannerLink(page, english.layout_account)],
    ["new password", newPasswordInput(page)],
    ["show password button", showButton(page)],
    ["button", saveButton(page)],
  ]);
});

test("SC-005 the keyboard goes from the login button to the reset link and then to sign up", async ({
  page,
}) => {
  await open(page, "/log-in", english.log_in_title);
  await button(page, english.log_in_submit).focus();
  await page.keyboard.press("Tab");
  await expect(link(page, english.log_in_forgot)).toBeFocused();
  await page.keyboard.press("Tab");
  await expect(link(page, english.sign_up_link)).toBeFocused();
});

test("SC-005 a player resets the password with only the keyboard", async ({ page, browser }) => {
  const account = await createAccount(browser);
  await open(page, "/log-in", english.log_in_title);
  await tabTo(page, link(page, english.log_in_forgot));
  await page.keyboard.press("Enter");
  await expect(heading(page)).toHaveText(english.forgot_password_title);
  await tabTo(page, emailInput(page));
  await page.keyboard.type(account.email);
  await page.keyboard.press("Enter");
  await expect(sentMessage(page)).toBeVisible();

  const sent = await waitForEmail(account.email, "email_password_reset_subject");
  await openReset(page, linkTo(sent, "/reset-password"));
  const password = newPassword();
  await tabTo(page, newPasswordInput(page));
  await page.keyboard.type(password);
  await page.keyboard.press("Tab");
  await expect(showButton(page)).toBeFocused();
  await page.keyboard.press("Tab");
  await expect(saveButton(page)).toBeFocused();
  await page.keyboard.press("Enter");
  await expectDone(page);

  await tabTo(page, emailInput(page));
  await page.keyboard.type(account.email);
  await page.keyboard.press("Tab");
  await page.keyboard.type(password);
  await page.keyboard.press("Enter");
  await expect(heading(page)).toHaveText(english.account_title);
});

test("SC-005 the keyboard follows the links of a used link", async ({ page, browser }) => {
  const account = await createAccount(browser);
  const resetLink = await resetLinkFor(browser, account.email);
  await openReset(page, resetLink);
  await save(page, newPassword());
  await expectDone(page);

  await page.goto(resetLink, { waitUntil: "networkidle" });
  await tabTo(page, link(page, english.log_in_link));
  await page.keyboard.press("Tab");
  await expect(link(page, english.confirm_email_ask_new)).toBeFocused();
  await page.keyboard.press("Enter");
  await expect(heading(page)).toHaveText(english.forgot_password_title);
});

// ---------------------------------------------------------------------------------------------
// SC-005 and FR-017: every state, with axe, on a small screen and in the test language

type Check = (page: Page, state: string) => Promise<void>;

async function forgotStates(page: Page, w: Words, check: Check, tooMany: RegExp): Promise<void> {
  await openForgot(page, w);
  await check(page, "request, empty");
  await sendButton(page, w).click();
  await expect(main(page).getByText(w.error_field_required)).toBeVisible();
  await check(page, "request, empty field");

  await sendForgot(page, newEmail(), w);
  await expect(main(page).getByText(w.forgot_password_sent)).toBeVisible();
  await check(page, "request, sent");

  const network = await holdForms(page);
  try {
    await sendButton(page, w).click();
    await expect(button(page, w.confirm_email_new_busy)).toBeVisible();
    await check(page, "request, sending");
  } finally {
    network.release();
  }
  await expect(main(page).getByText(w.forgot_password_sent)).toBeVisible();
  await page.unrouteAll({ behavior: "wait" });

  // Two requests are used. The limit of one connection is 10.
  for (let sent = 0; sent < 8; sent++) await sendForgot(page, newEmail(), w);
  await openForgot(page, w);
  await sendForgot(page, newEmail(), w);
  await expect(main(page).getByText(tooMany)).toBeVisible();
  await check(page, "request, too many");

  // The second web server has no test language, so the connection is taken away instead.
  await openForgot(page, w);
  await emailInput(page, w).fill(newEmail());
  await page.context().setOffline(true);
  await sendButton(page, w).click();
  await expect(main(page).getByText(w.error_service_unavailable)).toBeVisible();
  await check(page, "request, unreachable");
  await page.context().setOffline(false);
}

async function resetStates(
  page: Page,
  browser: Browser,
  w: Words,
  check: Check,
  account: Details,
): Promise<void> {
  const older = await resetLinkFor(browser, account.email, 1);
  const newer = await resetLinkFor(browser, account.email, 2);

  await expect(async () => {
    await page.goto(older, { waitUntil: "networkidle" });
    await expect(heading(page)).toHaveText(w.confirm_email_failed_title, { timeout: 500 });
  }).toPass({ timeout: 10_000 });
  await expectFailedLink(page, "replaced", w);
  await check(page, "reset, replaced link");

  await openReset(page, newer, w);
  await check(page, "reset, empty");
  await saveButton(page, w).click();
  await expect(main(page).getByText(w.error_field_required)).toBeVisible();
  await check(page, "reset, empty field");
  await save(page, "1q2w3e4r5t6y", w);
  await expect(main(page).getByText(w.error_field_too_common)).toBeVisible();
  await check(page, "reset, common password");

  await newPasswordInput(page, w).fill(newPassword());
  const network = await holdForms(page);
  try {
    await saveButton(page, w).click();
    await expect(button(page, w.reset_password_busy)).toBeVisible();
    await check(page, "reset, sending");
  } finally {
    network.release();
  }
  await expectDone(page, w);
  await page.unrouteAll({ behavior: "wait" });
  await check(page, "log in, after a reset");

  await page.goto(newer, { waitUntil: "networkidle" });
  await expectFailedLink(page, "used", w);
  await check(page, "reset, used link");

  await page.goto("/reset-password", { waitUntil: "networkidle" });
  await expectFailedLink(page, "unknown", w);
  await check(page, "reset, unknown link");

  const expired = await resetLinkFor(browser, account.email, 3);
  expireLinks(account.email);
  await page.goto(expired, { waitUntil: "networkidle" });
  await expectFailedLink(page, "expired", w);
  await check(page, "reset, expired link");

  await open(page, "/log-in", w.log_in_title);
  const locked = newEmail();
  for (let attempt = 1; attempt <= 6; attempt++) {
    await logIn(page, locked, `wrong-password-${attempt}`, w);
    await expect(loginPassword(page, w)).toHaveValue("");
  }
  await expect(link(page, w.forgot_password_title)).toBeVisible();
  await check(page, "log in, locked with the link to a reset");
}

const accessibleAndSmall: Check = async (page, state) => {
  await test.step(state, async () => {
    await expectAccessible(page);
    await expectFitsSmallScreen(page, state);
  });
};

/** Settings and what the player typed stay as they are in every language. */
const inTestLanguage: Check = async (page, state) => {
  await test.step(state, async () => {
    await expectTranslated(page, state, [productName(), supportEmail(), productDomain()]);
    await expectFitsSmallScreen(page, state);
  });
};

test("SC-005 the request page: no accessibility errors, and every state fits 320 pixels", async ({
  page,
}) => {
  test.setTimeout(120_000);
  await forgotStates(page, english, accessibleAndSmall, tooManyMessage());
});

test("SC-005 the reset page: no accessibility errors, and every state fits 320 pixels", async ({
  page,
  browser,
}) => {
  test.setTimeout(150_000);
  await resetStates(page, browser, english, accessibleAndSmall, await createAccount(browser));
});

test("FR-017 the request page: every text is in the test language, also at 320 pixels", async ({
  page,
  context,
  baseURL,
}) => {
  test.setTimeout(120_000);
  await chooseTestLanguage(context, baseURL!);
  await forgotStates(page, inTestWords(), inTestLanguage, tooManyMessage("en-XA"));
});

test("FR-017 the reset page: every text is in the test language, also at 320 pixels", async ({
  page,
  context,
  baseURL,
  browser,
}) => {
  test.setTimeout(150_000);
  const account = await createAccount(browser);
  await chooseTestLanguage(context, baseURL!);
  await resetStates(page, browser, inTestWords(), inTestLanguage, account);
});

test("FR-017 the texts of the reset pages are in the translation files", () => {
  const changed = translations("en-XA");
  for (const key of [...keys, "error_too_many_requests_minutes"]) {
    expect.soft(source[key], `${key} in en.json`).toBeDefined();
    expect.soft(changed[key], `${key} in en-XA.json`).toBeDefined();
  }
});
