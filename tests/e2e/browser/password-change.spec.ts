import { type Browser, type BrowserContext, type Page } from "@playwright/test";
import {
  askForResetLink,
  button,
  createAccount,
  type Details,
  errorTitle,
  expectAccountPage,
  heading,
  link,
  logIn,
  logInElsewhere,
  logInToAccount,
  main,
  newPassword,
  open,
  pageTitle,
  productDomain,
  resetPasswordWith,
  sentForms,
  text,
} from "../support/accounts.ts";
import { holdForms } from "../support/checks.ts";
import { connectionHeaders, expect, test } from "../support/connection.ts";
import { linkTo, waitForEmails } from "../support/mail.ts";
import { formOf, sendFromOtherWebsite } from "../support/other-website.ts";
import { announcement, offlineUrl, productName, shown, supportEmail } from "../support/status.ts";

// User story 2 of specs/003-profile-account-deletion, as a player meets it, with the texts of
// "Pages of user story 2" in plan.md. Accessibility, the keyboard, small screens, the test language
// and the privacy policy are in password-change-accessibility.spec.ts. The field codes, the records
// and what is left in the database are in the API tests.

test.describe.configure({ timeout: 90_000 });
// A control that is missing fails the test soon, and not only at the end of its time.
test.use({ actionTimeout: 10_000 });

const words = {
  title: "Change your password",
  intro:
    "When you save it, you are logged out on all other devices. You stay logged in here. Reset links that you have not used stop working.",
  current: "Current password",
  showCurrent: "Show current password",
  new: "New password",
  showNew: "Show new password",
  submit: "Save new password",
  busy: "Saving…",
  back: "Back to your account",
  wrongCurrent: "This is not your current password. Please check it and try again.",
  failed:
    "We could not confirm that your password was changed. Please try again in a moment. If you are then asked to log in, try your new password first.",
  tooLong: "Please use at most 128 characters.",
  locked: "Too many attempts. Please wait 15 minutes or reset your password.",
  reset: "Reset your password",
  accountLink: "Change password",
  changed: "Your password was changed. Your other devices are logged out.",
  accountTitle: "Your account",
  logOut: "Log out",
  logInNeeded: "Log in to see your account.",
  invalidCredentials:
    "The email address or password is wrong, or the email address is not confirmed yet. Please check what you typed and try again.",
  emailSubject: "Your password was changed",
};

// ---------------------------------------------------------------------------------------------
// What a player finds and does

const currentField = (page: Page) => main(page).getByLabel(words.current, { exact: true });
const newField = (page: Page) => main(page).getByLabel(words.new, { exact: true });
const submitButton = (page: Page) => button(page, words.submit);

const openChange = (page: Page) => open(page, "/account/password", words.title);

async function fill(page: Page, current: string, next: string): Promise<void> {
  await currentField(page).fill(current);
  await newField(page).fill(next);
}

/** Types into the form that is open, sends it and waits for the answer of the server. */
async function send(page: Page, current: string, next: string): Promise<void> {
  const answered = page.waitForResponse((one) => one.request().method() === "POST");
  await fill(page, current, next);
  await submitButton(page).click();
  await answered;
}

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

/** The account page after a change, with its message. */
async function expectChanged(page: Page, account: Details): Promise<void> {
  await expect(shown(page, words.changed)).toBeVisible();
  await expectAddress(page, { path: "/account", done: "password" });
  await expect(heading(page)).toHaveText(words.accountTitle);
  await expect(main(page)).toContainText(account.email);
}

/** The login page that a private page leads to without a session. */
async function expectAskedToLogIn(page: Page, next = "/account/password"): Promise<void> {
  await expect(heading(page)).toHaveText(text.logInTitle);
  await expectAddress(page, { path: "/log-in", next });
  await expect(shown(page, words.logInNeeded)).toBeVisible();
}

const sessionCookie = async (context: BrowserContext) =>
  (await context.cookies()).find((cookie) => cookie.name === "session");

/** Runs `use` in another browser with its own connection, so the test's own limits stay as they are. */
async function inOtherBrowser(
  browser: Browser,
  use: (page: Page, context: BrowserContext) => Promise<void>,
): Promise<void> {
  const context = await browser.newContext({ extraHTTPHeaders: connectionHeaders() });
  try {
    await use(await context.newPage(), context);
  } finally {
    await context.close();
  }
}

const expectLoginWorks = (browser: Browser, account: Details) =>
  inOtherBrowser(browser, (page) => logInToAccount(page, account));

const expectLoginRefused = (browser: Browser, account: Details, message: string) =>
  inOtherBrowser(browser, async (page, context) => {
    await open(page, "/log-in", text.logInTitle);
    await logIn(page, account);
    await expect(shown(page, message)).toBeVisible();
    expect(await sessionCookie(context), "no session").toBeUndefined();
  });

/** The email address for password managers, which nobody sees or reaches (plan.md). */
async function expectAddressForManagers(page: Page, account: Details): Promise<void> {
  // The first input of the form that is not one of the hidden values of a framework.
  const address = main(page).locator("form input:not([type=hidden])").first();
  await expect(address).toHaveAttribute("type", "email");
  await expect(address).toHaveValue(account.email);
  await expect(address).toHaveAttribute("autocomplete", "username");
  await expect(address).toHaveAttribute("hidden");
  await expect(address).toHaveAttribute("readonly");
  await expect(address).toBeHidden();
}

/** The field shows this problem, and the form says that something needs a change. */
async function expectFieldError(page: Page, field: "current" | "new", message: string) {
  const target = field === "current" ? currentField(page) : newField(page);
  // The description of the new password also holds its hint.
  await expect(target).toHaveAccessibleDescription(
    new RegExp(message.replaceAll(/[.*+?^${}()|[\]\\]/g, "\\$&")),
  );
  await expect(shown(page, text.validationFailed)).toBeVisible();
  await expect(page).toHaveTitle(errorTitle(words.title));
  await expectAddress(page, { path: "/account/password" });
}

async function expectBothEmpty(page: Page): Promise<void> {
  await expect(currentField(page)).toHaveValue("");
  await expect(newField(page)).toHaveValue("");
}

// ---------------------------------------------------------------------------------------------
// The scenarios, each with and without JavaScript

for (const javaScript of [true, false]) {
  test.describe(javaScript ? "with JavaScript" : "without JavaScript", () => {
    test.use({ javaScriptEnabled: javaScript });

    // One run keeps "Stay logged in" and the other does not have it.
    const stay = javaScript;

    test(`US2-AS1 the change keeps this browser logged in ${stay ? "with" : "without"} 'Stay logged in', ends all other sessions and tells the player by email`, async ({
      page,
      context,
      browser,
    }) => {
      const account = await createAccount(browser);
      const password = newPassword();
      await logInToAccount(page, account, { stay });
      const other = await logInElsewhere(browser, account, { stay: !stay });
      // The other browser has the form open while this one changes the password.
      await openChange(other.page);
      const resetLink = await askForResetLink(browser, account.email);
      const oldCookies = await context.cookies();
      const oldKey = (await sessionCookie(context))!.value;

      await test.step("the account page links to the form, between the card and Log out", async () => {
        const target = link(page, words.accountLink);
        await expect(target).toHaveAttribute("href", /\/account\/password$/);
        const top = (await target.boundingBox())!.y;
        const address = (await main(page).getByText(account.email).boundingBox())!;
        expect(top, "below the card").toBeGreaterThan(address.y + address.height);
        const logOut = (await button(page, words.logOut).boundingBox())!;
        expect(top, "above Log out").toBeLessThan(logOut.y);
        await expect(shown(page, words.changed)).toHaveCount(0);
        await target.click();
        await expect(heading(page)).toHaveText(words.title);
        await expectAddress(page, { path: "/account/password" });
      });

      await test.step("change, sent with Enter", async () => {
        await fill(page, account.password, password);
        await newField(page).press("Enter");
        await expectChanged(page, account);
        await expect(page).toHaveTitle(pageTitle(words.accountTitle));
      });

      await test.step("this browser has a new key with the same lifetime", async () => {
        const cookie = (await sessionCookie(context))!;
        expect(cookie.value === oldKey, "the same key as before").toBe(false);
        expect(cookie).toMatchObject({ httpOnly: true, sameSite: "Lax", path: "/" });
        if (stay) {
          const days = (cookie.expires - Date.now() / 1000) / 86_400;
          expect(days, "days that the browser keeps the cookie").toBeGreaterThan(399);
        } else {
          expect(cookie.expires, "until the browser closes").toBe(-1);
        }
        await open(page, "/account", words.accountTitle);
        await expectAccountPage(page, account);
        // The message belongs to the change only.
        await expect(shown(page, words.changed)).toHaveCount(0);
        await open(page, "/account?done=other", words.accountTitle);
        await expect(shown(page, words.changed)).toHaveCount(0);
      });

      await test.step("the form that was open in the other browser changes nothing", async () => {
        await fill(other.page, password, newPassword());
        await submitButton(other.page).click();
        await expectAskedToLogIn(other.page);
        await other.context.close();
      });

      await test.step("a copy of the old cookie does not work", async () => {
        await inOtherBrowser(browser, async (copy, copyContext) => {
          await copyContext.addCookies(oldCookies);
          await copy.goto("/account", { waitUntil: "networkidle" });
          await expectAskedToLogIn(copy, "/account");
        });
      });

      await test.step("only the new password works, and the reset link no longer", async () => {
        await expectLoginRefused(browser, account, words.invalidCredentials);
        await expectLoginWorks(browser, { ...account, password });
        await page.goto(resetLink);
        await expect(heading(page)).toHaveText(text.failedTitle);
      });

      await test.step("the notice", async () => {
        // The confirmation, the reset link and the notice.
        const [notice] = await waitForEmails(account.email, 3);
        expect(notice.subject).toBe(words.emailSubject);
        expect(notice.from).toEqual({ name: productName(), address: supportEmail() });
        expect(notice.text.replaceAll("\r\n", "\n").trim()).toBe(
          [
            `The password of your ${productName()} account was changed. Your account was logged out on all other devices.`,
            "If this was you, you do not need to do anything.",
            "If this was not you, set a new password now:",
            linkTo(notice, "/forgot-password"),
            "Also change the password of your email account, because someone else may be able to read your emails.",
            `${productName()}\n${productDomain()}\nQuestions or problems? ${supportEmail()}`,
          ].join("\n\n"),
        );
      });
    });

    test("US2-AS2 US2-AS3 a wrong current password or a new one that breaks the rules is shown at its field and changes nothing", async ({
      page,
      browser,
    }) => {
      const account = await createAccount(browser);
      const good = newPassword();

      await test.step("without a session, the page asks to log in and leads back", async () => {
        await page.goto("/account/password", { waitUntil: "networkidle" });
        await expectAskedToLogIn(page);
        await logIn(page, account);
        await expect(heading(page)).toHaveText(words.title);
        await expectAddress(page, { path: "/account/password" });
      });

      await test.step("the form", async () => {
        const response = await openChange(page);
        expect(response.headers()["cache-control"]).toContain("no-store");
        await expect(page).toHaveTitle(pageTitle(words.title));
        await expect(shown(page, words.intro)).toBeVisible();
        await expect(shown(page, text.allRequired)).toBeVisible();
        for (const field of [currentField(page), newField(page)]) {
          await expect(field).toHaveAttribute("type", "password");
          await expect(field).toHaveAttribute("required", "");
          await expect(field).toHaveValue("");
        }
        await expect(currentField(page)).toHaveAttribute("name", "currentPassword");
        await expect(currentField(page)).toHaveAttribute("autocomplete", "current-password");
        await expect(currentField(page)).toHaveAccessibleDescription("");
        await expect(newField(page)).toHaveAttribute("name", "newPassword");
        await expect(newField(page)).toHaveAttribute("autocomplete", "new-password");
        await expect(newField(page)).toHaveAccessibleDescription(text.passwordHint);
        // Without JavaScript, a button to show a password would do nothing, so there is none.
        for (const show of [words.showCurrent, words.showNew]) {
          await expect(button(page, show)).toHaveCount(javaScript ? 1 : 0);
          if (javaScript) await expect(button(page, show)).toBeVisible();
        }
        await expect(link(page, words.back)).toHaveAttribute("href", /\/account$/);
        await expectAddressForManagers(page, account);
      });

      const sent = sentForms(page);
      await test.step("both empty", async () => {
        await submitButton(page).click();
        await expectFieldError(page, "current", text.required);
        await expectFieldError(page, "new", text.required);
        // With JavaScript, the browser finds this and sends nothing.
        expect(sent).toHaveLength(javaScript ? 0 : 1);
      });

      // What the browser and the web server check themselves.
      for (const [name, current, next, field, message] of [
        ["a short new password", "wrong-password-0", "short", "new", text.passwordTooShort],
        ["11 spaces", account.password, " ".repeat(11), "new", text.passwordTooShort],
        ["a new one of 129", account.password, "x".repeat(129), "new", words.tooLong],
        ["a current one of 129", "x".repeat(129), good, "current", words.tooLong],
        ["other characters", account.password, "é".repeat(12), "new", text.passwordCharacters],
      ] as const) {
        await test.step(name, async () => {
          await openChange(page);
          const before = sent.length;
          await fill(page, current, next);
          await submitButton(page).click();
          await expectFieldError(page, field, message);
          // The fields are checked before the password.
          await expect(shown(page, words.wrongCurrent)).toHaveCount(0);
          if (javaScript) {
            // Only the browser's own check failed, so what was typed stays.
            expect(sent).toHaveLength(before);
            await expect(currentField(page)).toHaveValue(current);
            await expect(newField(page)).toHaveValue(next);
          } else {
            await expectBothEmpty(page);
            expect(await page.content()).not.toContain(current);
          }
        });
      }

      // What only the API knows.
      for (const [name, current, next, field, message] of [
        ["a common new password", account.password, "1q2w3e4r5t6y", "new", text.tooCommon],
        ["a wrong current password", newPassword(), good, "current", words.wrongCurrent],
      ] as const) {
        await test.step(name, async () => {
          await openChange(page);
          await send(page, current, next);
          await expectFieldError(page, field, message);
          await expectBothEmpty(page);
          const content = await page.content();
          expect(content).not.toContain(current);
          expect(content).not.toContain(next);
          await expectAddressForManagers(page, account);
        });
      }

      await open(page, "/account", words.accountTitle);
      await expectAccountPage(page, account);
      await expectLoginWorks(browser, account);
    });
  });
}

// ---------------------------------------------------------------------------------------------
// The login lock (FR-002). What it shows with JavaScript is in the accessibility tests.

test.describe("without JavaScript", () => {
  test.use({ javaScriptEnabled: false });

  test("US2-AS2 wrong current passwords count towards the login lock, the player stays logged in, and a reset ends it", async ({
    page,
    context,
    browser,
  }) => {
    const account = await createAccount(browser);
    await logInToAccount(page, account);
    for (let attempt = 1; attempt <= 5; attempt++) {
      await openChange(page);
      await send(page, `wrong-password-${attempt}`, newPassword());
      await expectFieldError(page, "current", words.wrongCurrent);
    }

    await openChange(page);
    await send(page, account.password, newPassword());

    await expect(shown(page, words.locked)).toBeVisible();
    await expect(link(page, words.reset)).toHaveAttribute("href", /\/forgot-password$/);
    await expect(page).toHaveTitle(errorTitle(words.title));
    await expectAddress(page, { path: "/account/password" });
    await expectBothEmpty(page);
    expect(await sessionCookie(context), "still logged in").toBeDefined();
    await open(page, "/account", words.accountTitle);
    await expectAccountPage(page, account);
    await expectLoginRefused(browser, account, words.locked);

    const password = newPassword();
    await resetPasswordWith(browser, await askForResetLink(browser, account.email), password);
    await logInToAccount(page, { ...account, password });
    await openChange(page);
    // The same password again is accepted (spec, edge cases).
    await send(page, password, password);
    await expectChanged(page, account);
  });
});

// ---------------------------------------------------------------------------------------------
// Another website (FR-001, research.md 11 of 003)

test("US2-AS1 a password change sent from another website is refused and changes nothing", async ({
  page,
  browser,
}) => {
  const account = await createAccount(browser);
  await logInToAccount(page, account);
  // The page is opened first: the app refuses such a form also for a page that does not exist.
  await openChange(page);
  const password = newPassword();
  await fill(page, account.password, password);
  const form = await formOf(page);
  expect(form.fields.map(([, one]) => one)).toEqual(
    expect.arrayContaining([account.password, password]),
  );

  expect(await sendFromOtherWebsite(page, form), "from a form of another website").toBe(403);
  // The same, with the session cookie surely sent along.
  const response = await page.request.post(form.action, {
    form: Object.fromEntries(form.fields),
    headers: { origin: "http://another-website.test", accept: "text/html" },
    maxRedirects: 0,
  });
  expect(response.status(), "with the cookie").toBe(403);
  await expectLoginWorks(browser, account);

  // Our own page sends the same form with success, so only its origin was the reason.
  await openChange(page);
  await send(page, account.password, password);
  await expectChanged(page, account);
});

// ---------------------------------------------------------------------------------------------
// Sending and failures, with JavaScript

test("US2-AS1 while saving, the form is not sent twice; when no answer comes, the page says what to try", async ({
  page,
  context,
  browser,
}) => {
  const account = await createAccount(browser);
  await logInToAccount(page, account);
  await openChange(page);
  const password = newPassword();

  await test.step("sending", async () => {
    await fill(page, newPassword(), password);
    const network = await holdForms(page);
    try {
      await newField(page).press("Enter");
      const busy = button(page, words.busy);
      await expect(busy).toHaveAttribute("aria-disabled", "true");
      await expect(busy).not.toHaveAttribute("disabled");
      await expect(announcement(page)).toHaveText(words.busy);
      await expect(currentField(page)).toHaveAttribute("readonly");
      await expect(newField(page)).toHaveAttribute("readonly");
      await newField(page).press("Enter");
      await busy.click({ force: true });
    } finally {
      network.release();
    }
    await expectFieldError(page, "current", words.wrongCurrent);
    expect(network.sent, "forms that were sent").toHaveLength(1);
    await page.unrouteAll({ behavior: "wait" });
  });

  await test.step("the API cannot be reached", async () => {
    // The form goes to the second web server, whose API has nothing listening, with the same cookie.
    await page.route("**/account/password**", async (route) => {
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
    await openChange(page);
    await send(page, account.password, password);

    await expect(shown(page, words.failed)).toBeVisible();
    await expect(page).toHaveTitle(errorTitle(words.title));
    await expectBothEmpty(page);
    expect(await sessionCookie(context), "still logged in").toBeDefined();
    await page.unrouteAll({ behavior: "wait" });
    await expectLoginWorks(browser, account);
  });

  await test.step("only the answer is lost", async () => {
    const cookies = await context.cookies();
    // The password changes, but the answer never arrives.
    await page.route("**/account/password**", async (route) => {
      if (route.request().method() !== "POST") return route.fallback();
      await route.fetch({ maxRedirects: 0 });
      await route.abort("connectionreset");
    });
    await fill(page, account.password, password);
    await submitButton(page).click();
    await expect(shown(page, words.failed)).toBeVisible();
    await page.unrouteAll({ behavior: "wait" });
    // A browser that got no answer still has its old cookie.
    await context.addCookies(cookies);

    await fill(page, account.password, password);
    await submitButton(page).click();

    await expectAskedToLogIn(page);
    await logIn(page, { ...account, password });
    await expect(heading(page)).toHaveText(words.title);
  });
});
