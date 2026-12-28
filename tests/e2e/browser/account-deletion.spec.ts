import { type Browser, type BrowserContext, type Page } from "@playwright/test";
import {
  askForResetLink,
  button,
  confirmWith,
  createAccount,
  type Details,
  errorTitle,
  expectAccountPage,
  fillSignUp,
  heading,
  link,
  logIn,
  logInElsewhere,
  logInToAccount,
  main,
  newDetails,
  newPassword,
  open,
  pageTitle,
  passwordField,
  productDomain,
  refuseToDelete,
  resetPasswordWith,
  sentForms,
  signUpForLink,
  text,
} from "../support/accounts.ts";
import { bannerLink, holdForms } from "../support/checks.ts";
import { connectionHeaders, expect, test } from "../support/connection.ts";
import { emailsTo, linksIn, linkTo, newEmail, waitForEmails } from "../support/mail.ts";
import { formOf, sendFromOtherWebsite } from "../support/other-website.ts";
import { announcement, offlineUrl, productName, shown, supportEmail } from "../support/status.ts";

// User story 1 of specs/003-profile-account-deletion, as a player meets it, with the texts of
// "Pages of user story 1" in plan.md. Accessibility, the keyboard, small screens and the test
// language are in account-deletion-accessibility.spec.ts. The order of the checks, the records and
// what is left in the database are in the API tests.

test.describe.configure({ timeout: 90_000 });
// A control that is missing fails the test soon, and not only at the end of its time.
test.use({ actionTimeout: 10_000 });

const words = {
  title: "Delete your account",
  warning: "This deletes your account at once. You cannot undo it.",
  removedTitle: "What we delete now",
  removed: [
    "Your email address, display name and password",
    "Your language and the terms that you accepted",
    "Your logins on all devices",
    "The links in our emails and the count of failed logins",
  ],
  keptTitle: "What we keep for a while",
  kept: [
    "Security records with IP addresses, until they are 90 days old. They are no longer linked to your account.",
    "The ID of your account and the time of deletion, for 30 days, so that a backup cannot bring the account back",
    "Backups, which may hold your data for up to 30 days",
    "The limits on emails to your address, for about an hour",
  ],
  privacy: "Read more in the privacy policy",
  passwordHint: "Enter your password to confirm.",
  submit: "Delete my account",
  busy: "Deleting…",
  back: "Back to your account",
  wrongPassword: "This is not your password. Please check it and try again.",
  failed: "We could not confirm that your account was deleted. Please try again in a moment.",
  tooLong: "Please use at most 128 characters.",
  locked: "Too many attempts. Please wait 15 minutes or reset your password.",
  reset: "Reset your password",
  deletedTitle: "Your account was deleted",
  deletedText: "You are logged out on all devices. An email to confirm this is on its way.",
  home: "Go to the start page",
  accountLink: "Delete account",
  accountTitle: "Your account",
  logOut: "Log out",
  logInNeeded: "Log in to see your account.",
  invalidCredentials:
    "The email address or password is wrong, or the email address is not confirmed yet. Please check what you typed and try again.",
  emailSubject: "Your account was deleted",
};

const tooManyMessage = /^Too many attempts\. Please try again in \d+ minutes?\.$/;

// ---------------------------------------------------------------------------------------------
// What a player finds and does

const submitButton = (page: Page) => button(page, words.submit);

const openDelete = (page: Page) => open(page, "/account/delete", words.title);

/** Types the password into the form that is open, and sends it. */
async function confirmDeletion(page: Page, password: string): Promise<void> {
  await passwordField(page).fill(password);
  await submitButton(page).click();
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

/** The page that says that it is done. */
async function expectDeleted(page: Page): Promise<void> {
  await expect(heading(page)).toHaveText(words.deletedTitle);
  await expectAddress(page, { path: "/account-deleted" });
  await expect(shown(page, words.deletedText)).toBeVisible();
}

/** The login page that a private page leads to without a session. */
async function expectAskedToLogIn(page: Page, next = "/account/delete"): Promise<void> {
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

/** A login in another browser, which shows that the account still exists and works. */
const expectLoginWorks = (browser: Browser, account: Details) =>
  inOtherBrowser(browser, (page) => logInToAccount(page, account));

const expectLoginRefused = (browser: Browser, account: Details, message: string) =>
  inOtherBrowser(browser, async (page, context) => {
    await open(page, "/log-in", text.logInTitle);
    await logIn(page, account);
    await expect(shown(page, message)).toBeVisible();
    expect(await sessionCookie(context), "no session").toBeUndefined();
  });

/** A new, confirmed player who is logged in and has the deletion page open. */
async function onDeletePage(page: Page, browser: Browser): Promise<Details> {
  const account = await createAccount(browser);
  await logInToAccount(page, account);
  await openDelete(page);
  return account;
}

const deletionEmails = async (address: string) =>
  (await emailsTo(address)).filter((email) => email.subject === words.emailSubject);

/** The one final email to the address. */
async function waitForDeletionEmail(address: string) {
  await expect
    .poll(async () => (await deletionEmails(address)).length, {
      message: `the email "${words.emailSubject}" to ${address}`,
      timeout: 30_000,
    })
    .toBe(1);
  return (await deletionEmails(address))[0];
}

/** Nothing was deleted, and the field shows this problem. */
async function expectRefusedPassword(page: Page, message: string): Promise<void> {
  // The description of the field also holds its hint.
  await expect(passwordField(page)).toHaveAccessibleDescription(
    new RegExp(message.replaceAll(".", "\\.")),
  );
  await expect(shown(page, text.validationFailed)).toBeVisible();
  await expect(page).toHaveTitle(errorTitle(words.title));
  await expectAddress(page, { path: "/account/delete" });
}

// ---------------------------------------------------------------------------------------------
// The scenarios, each with and without JavaScript

for (const javaScript of [true, false]) {
  test.describe(javaScript ? "with JavaScript" : "without JavaScript", () => {
    test.use({ javaScriptEnabled: javaScript });

    test("US1-AS1 the account page ends with a link to delete the account", async ({
      page,
      browser,
    }) => {
      const account = await createAccount(browser);
      await logInToAccount(page, account);

      await expect(main(page).getByRole("link").last()).toHaveText(words.accountLink);
      const logOut = (await button(page, words.logOut).boundingBox())!;
      const deletion = (await link(page, words.accountLink).boundingBox())!;
      expect(deletion.y, "below Log out").toBeGreaterThan(logOut.y + logOut.height);

      await link(page, words.accountLink).click();
      await expect(heading(page)).toHaveText(words.title);
      await expectAddress(page, { path: "/account/delete" });
    });

    test("US1-AS1 the page says what is removed and kept and that it cannot be undone, and asks for the password", async ({
      page,
      browser,
    }) => {
      const account = await createAccount(browser);
      await logInToAccount(page, account);
      const response = await openDelete(page);

      expect(response.headers()["cache-control"]).toContain("no-store");
      await expect(page).toHaveTitle(pageTitle(words.title));
      await expect(shown(page, words.warning)).toBeVisible();
      await expect(main(page).getByRole("heading", { level: 2 })).toHaveText([
        words.removedTitle,
        words.keptTitle,
      ]);
      await expect(main(page).getByRole("listitem")).toHaveText([...words.removed, ...words.kept]);
      await expect(link(page, words.privacy)).toHaveAttribute("href", /\/privacy$/);
      await expect(link(page, words.back)).toHaveAttribute("href", /\/account$/);
      await expect(passwordField(page)).toHaveAttribute("type", "password");
      await expect(passwordField(page)).toHaveAttribute("autocomplete", "current-password");
      await expect(passwordField(page)).toHaveAccessibleDescription(words.passwordHint);
      await expect(passwordField(page)).toHaveValue("");
      await expect(submitButton(page)).toBeVisible();

      // Looking at the page deletes nothing.
      await link(page, words.back).click();
      await expectAccountPage(page, account);
    });

    test("US1-AS1 without a session, the page asks to log in and leads back", async ({
      page,
      browser,
    }) => {
      const account = await createAccount(browser);
      const response = (await page.goto("/account/delete", { waitUntil: "networkidle" }))!;
      expect(response.status()).toBe(200);
      await expectAskedToLogIn(page);

      await logIn(page, account);

      await expect(heading(page)).toHaveText(words.title);
      await expectAddress(page, { path: "/account/delete" });
    });

    test("US1-AS2 US1-AS4 the right password deletes the account, ends every session and no old session works", async ({
      page,
      context,
      browser,
    }) => {
      const account = await createAccount(browser);
      await logInToAccount(page, account, { stay: true });
      const other = await logInElsewhere(browser, account);
      const oldCookies = await context.cookies();
      await openDelete(page);

      await confirmDeletion(page, account.password);

      await expectDeleted(page);
      await expect(page).toHaveTitle(pageTitle(words.deletedTitle));
      expect(await sessionCookie(context), "the cookie is removed").toBeUndefined();

      await other.page.reload({ waitUntil: "networkidle" });
      await expectAskedToLogIn(other.page, "/account");
      await other.context.close();
      // A copy of the old cookie does not work either.
      await context.addCookies(oldCookies);
      await page.goto("/account", { waitUntil: "networkidle" });
      await expectAskedToLogIn(page, "/account");
      await waitForDeletionEmail(account.email);
    });

    test("US1-AS2 the final email names the product and the support address, and has no link and no display name", async ({
      page,
      browser,
    }) => {
      const account = await onDeletePage(page, browser);
      await confirmDeletion(page, account.password);
      await expectDeleted(page);

      const email = await waitForDeletionEmail(account.email);

      expect(email.from).toEqual({ name: productName(), address: supportEmail() });
      expect(email.text.replaceAll("\r\n", "\n").trim()).toBe(
        [
          `Your ${productName()} account with this email address was deleted.`,
          "If you asked for this, you do not need to do anything.",
          `If you did not ask for this, write to us at ${supportEmail()}. Someone may know your password. Change it wherever else you use it, and also the password of your email account.`,
          `${productName()}\n${productDomain()}\nQuestions or problems? ${supportEmail()}`,
        ].join("\n\n"),
      );
      expect(linksIn(email), "links").toEqual([]);
      expect(email.text).not.toContain(account.displayName);
      expect(email.text).not.toContain(account.password);
    });

    test("US1-AS3 a wrong password deletes nothing and is shown at its field", async ({
      page,
      browser,
    }) => {
      const account = await onDeletePage(page, browser);
      const wrong = newPassword();

      await confirmDeletion(page, wrong);

      await expectRefusedPassword(page, words.wrongPassword);
      await expect(passwordField(page)).toHaveValue("");
      expect(await page.content()).not.toContain(wrong);
      await open(page, "/account", words.accountTitle);
      await expectAccountPage(page, account);
      await expectLoginWorks(browser, account);
      expect(await deletionEmails(account.email)).toEqual([]);
    });

    test("US1-AS3 an empty or too long password deletes nothing and is shown at its field", async ({
      page,
      browser,
    }) => {
      const account = await onDeletePage(page, browser);

      await test.step("empty", async () => {
        await submitButton(page).click();
        await expectRefusedPassword(page, text.required);
      });
      await test.step("too long", async () => {
        await confirmDeletion(page, "x".repeat(129));
        await expectRefusedPassword(page, words.tooLong);
      });

      await expectLoginWorks(browser, account);
    });

    test("US1-AS3 wrong passwords start the lock, the player stays logged in, and a reset ends it", async ({
      page,
      context,
      browser,
    }) => {
      const account = await onDeletePage(page, browser);
      for (let attempt = 1; attempt <= 5; attempt++) {
        await openDelete(page);
        await confirmDeletion(page, `wrong-password-${attempt}`);
        await expectRefusedPassword(page, words.wrongPassword);
      }

      await openDelete(page);
      await confirmDeletion(page, account.password);

      await expect(shown(page, words.locked)).toBeVisible();
      await expect(link(page, words.reset)).toHaveAttribute("href", /\/forgot-password$/);
      await expect(page).toHaveTitle(errorTitle(words.title));
      await expectAddress(page, { path: "/account/delete" });
      await expect(passwordField(page)).toHaveValue("");
      expect(await sessionCookie(context), "still logged in").toBeDefined();
      await open(page, "/account", words.accountTitle);
      await expectAccountPage(page, account);
      // The wrong passwords count for logins too.
      await expectLoginRefused(browser, account, words.locked);

      const password = newPassword();
      await resetPasswordWith(browser, await askForResetLink(browser, account.email), password);
      await logInToAccount(page, { ...account, password });
      await openDelete(page);
      await confirmDeletion(page, password);
      await expectDeleted(page);
    });

    test("US1-AS3 a lock that someone else caused refuses the deletion", async ({
      page,
      browser,
    }) => {
      const account = await onDeletePage(page, browser);
      await inOtherBrowser(browser, async (other) => {
        await open(other, "/log-in", text.logInTitle);
        for (let attempt = 1; attempt <= 5; attempt++) {
          const answered = other.waitForResponse((one) => one.request().method() === "POST");
          await logIn(other, { email: account.email, password: `wrong-password-${attempt}` });
          await answered;
          await expect(shown(other, words.invalidCredentials)).toBeVisible();
        }
      });

      await confirmDeletion(page, account.password);

      await expect(shown(page, words.locked)).toBeVisible();
      await open(page, "/account", words.accountTitle);
      await expectAccountPage(page, account);
      expect(await deletionEmails(account.email)).toEqual([]);
    });

    test("US1-AS3 over the limit of password entries from one connection, the page says when to try again", async ({
      page,
      browser,
      baseURL,
    }) => {
      const account = await onDeletePage(page, browser);
      // With the login above, these are the 30 entries of one connection.
      for (let sent = 0; sent < 29; sent++) {
        const response = await page.request.post("/log-in", {
          form: { email: newEmail(), password: newPassword() },
          headers: { origin: baseURL!, accept: "text/html" },
          maxRedirects: 0,
        });
        expect(response.status(), `login ${sent + 1}`).toBe(401);
      }

      await confirmDeletion(page, account.password);

      await expect(main(page).getByText(tooManyMessage)).toBeVisible();
      await expect(page).toHaveTitle(errorTitle(words.title));
      await expectLoginWorks(browser, account);
    });

    test("US1-AS4 the old password and the old email links of a deleted account do not work", async ({
      page,
      browser,
    }) => {
      const account = newDetails();
      const confirmLink = await signUpForLink(page, account);
      await page.goto(confirmLink);
      await confirmWith(page, account.password);
      await expect(heading(page)).toHaveText(text.logInTitle);
      const resetLink = await askForResetLink(browser, account.email);
      await logInToAccount(page, account);
      await openDelete(page);
      await confirmDeletion(page, account.password);
      await expectDeleted(page);

      await expectLoginRefused(browser, account, words.invalidCredentials);

      await page.goto(resetLink);
      await expect(heading(page)).toHaveText(text.failedTitle);
      await expect(
        shown(page, "Please check that the link is complete, or ask for a new one."),
      ).toBeVisible();
      await expect(main(page).locator("input")).toHaveCount(0);
      // Before the deletion, this link would say that it was used.
      await page.goto(confirmLink);
      await expect(heading(page)).toHaveText(text.failedTitle);
      await expect(shown(page, text.unknown)).toBeVisible();
      await expect(main(page).locator("input")).toHaveCount(0);
    });

    test("US1-AS5 the email address and display name of a deleted account work for a new sign-up", async ({
      page,
      browser,
    }) => {
      const account = await onDeletePage(page, browser);
      await confirmDeletion(page, account.password);
      await expectDeleted(page);
      await waitForDeletionEmail(account.email);

      const again = { ...account, password: newPassword() };
      await open(page, "/sign-up", text.signUpTitle);
      await fillSignUp(page, again);
      await button(page, text.signUp).click();
      await expect(heading(page)).toHaveText(text.checkEmailTitle);

      // The confirmation of the first sign-up, the final email and the new confirmation.
      const [newest] = await waitForEmails(account.email, 3);
      await page.goto(linkTo(newest, "/confirm-email"));
      await confirmWith(page, again.password);
      await expect(heading(page)).toHaveText(text.logInTitle);
      await logInToAccount(page, again);
    });

    test("US1-AS2 a second tab cannot delete again and is asked to log in", async ({
      page,
      context,
      browser,
    }) => {
      const account = await onDeletePage(page, browser);
      const second = await context.newPage();
      await openDelete(second);
      const third = await context.newPage();
      await open(third, "/account", words.accountTitle);
      await passwordField(second).fill(account.password);

      await confirmDeletion(page, account.password);
      await expectDeleted(page);
      await submitButton(second).click();

      await expectAskedToLogIn(second);
      await third.reload({ waitUntil: "networkidle" });
      await expectAskedToLogIn(third, "/account");
      await waitForDeletionEmail(account.email);
    });

    test("US1-AS2 logged out in another tab while the form was open, nothing is deleted", async ({
      page,
      context,
      browser,
    }) => {
      const account = await onDeletePage(page, browser);
      await passwordField(page).fill(account.password);
      const second = await context.newPage();
      await open(second, "/account", words.accountTitle);
      await button(second, words.logOut).click();
      await expectAddress(second, { path: "/" });

      await submitButton(page).click();

      await expectAskedToLogIn(page);
      await expectLoginWorks(browser, account);
      expect(await deletionEmails(account.email)).toEqual([]);
    });

    test("US1-AS2 a session that was ended elsewhere while the form was open deletes nothing", async ({
      page,
      context,
      browser,
    }) => {
      const account = await onDeletePage(page, browser);
      await passwordField(page).fill(account.password);
      // A reset ends every session. This browser still has its cookie.
      const password = newPassword();
      await resetPasswordWith(browser, await askForResetLink(browser, account.email), password);
      expect(await sessionCookie(context), "the old cookie").toBeDefined();

      await submitButton(page).click();

      await expectAskedToLogIn(page);
      await expectLoginWorks(browser, { ...account, password });
      expect(await deletionEmails(account.email)).toEqual([]);
    });

    test("US1-AS2 a deletion that fails part way deletes nothing, sends nothing and can be tried again", async ({
      page,
      context,
      browser,
    }) => {
      const account = await onDeletePage(page, browser);
      const allow = refuseToDelete(account.email);
      try {
        await confirmDeletion(page, account.password);

        await expect(shown(page, words.failed)).toBeVisible();
        await expect(page).toHaveTitle(errorTitle(words.title));
        await expectAddress(page, { path: "/account/delete" });
        await expect(passwordField(page)).toHaveValue("");
        expect(await page.content()).not.toContain(account.password);
        expect(await sessionCookie(context), "still logged in").toBeDefined();
        await expectLoginWorks(browser, account);
      } finally {
        allow();
      }

      await confirmDeletion(page, account.password);
      await expectDeleted(page);
      // Only one: the failed try sent none.
      await waitForDeletionEmail(account.email);
    });

    test("US1-AS2 /account-deleted needs no session and is the same for everyone", async ({
      page,
      browser,
    }) => {
      const see = async () => {
        await open(page, "/account-deleted", words.deletedTitle);
        await expect(page).toHaveTitle(pageTitle(words.deletedTitle));
        await expect(shown(page, words.deletedText)).toBeVisible();
        await expect(main(page).getByRole("link")).toHaveText([words.home]);
        return main(page).innerText();
      };
      const visitor = await see();
      expect(await sessionCookie(page.context()), "no session").toBeUndefined();

      const account = await createAccount(browser);
      await logInToAccount(page, account);
      expect(await see(), "for a logged-in player").toBe(visitor);
      // Opening it deletes nothing and ends no session.
      await link(page, words.home).click();
      await expectAddress(page, { path: "/" });
      await bannerLink(page, "Account").click();
      await expectAccountPage(page, account);
    });
  });
}

// ---------------------------------------------------------------------------------------------
// Another website (FR-001, SC-003, research.md 11)

test("US1-AS2 a deletion sent from another website is refused and deletes nothing", async ({
  page,
  browser,
}) => {
  // The page is opened first: the app refuses such a form also for a page that does not exist.
  const account = await onDeletePage(page, browser);
  await passwordField(page).fill(account.password);
  const form = await formOf(page);
  expect(form.fields.map(([, one]) => one)).toContain(account.password);

  expect(await sendFromOtherWebsite(page, form), "from a form of another website").toBe(403);
  // The same, with the session cookie surely sent along.
  const response = await page.request.post(form.action, {
    form: Object.fromEntries(form.fields),
    headers: { origin: "http://another-website.test", accept: "text/html" },
    maxRedirects: 0,
  });
  expect(response.status(), "with the cookie").toBe(403);
  await open(page, "/account", words.accountTitle);
  await expectAccountPage(page, account);

  // Our own page sends the same form with success, so only its origin was the reason.
  await openDelete(page);
  await confirmDeletion(page, account.password);
  await expectDeleted(page);
});

// ---------------------------------------------------------------------------------------------
// Sending and failures, with JavaScript

test("US1-AS2 while deleting, the form is not sent twice", async ({ page, browser }) => {
  const account = await onDeletePage(page, browser);
  await passwordField(page).fill(account.password);
  const network = await holdForms(page);
  try {
    await passwordField(page).press("Enter");

    const busy = button(page, words.busy);
    await expect(busy).toHaveAttribute("aria-disabled", "true");
    await expect(busy).not.toHaveAttribute("disabled");
    await expect(announcement(page)).toHaveText(words.busy);
    await expect(passwordField(page)).toHaveAttribute("readonly");
    await passwordField(page).press("Enter");
    await busy.click({ force: true });
  } finally {
    network.release();
  }
  await expectDeleted(page);
  expect(network.sent, "forms that were sent").toHaveLength(1);
});

test("US1-AS2 when the connection is lost, the page says to try again and the account still works", async ({
  page,
  context,
  browser,
}) => {
  const account = await onDeletePage(page, browser);
  await context.setOffline(true);
  await confirmDeletion(page, account.password);

  await expect(shown(page, words.failed)).toBeVisible();
  await expect(page).toHaveTitle(errorTitle(words.title));
  expect(await sessionCookie(context), "still logged in").toBeDefined();

  await context.setOffline(false);
  await expectLoginWorks(browser, account);
  await confirmDeletion(page, account.password);
  await expectDeleted(page);
});

test("US1-AS2 when the API cannot be reached, the page says to try again and the account still works", async ({
  page,
  context,
  browser,
}) => {
  const account = await onDeletePage(page, browser);
  // The form goes to the second web server, whose API has nothing listening, with the same cookie.
  await page.route("**/account/delete**", async (route) => {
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
  const sent = sentForms(page);

  await confirmDeletion(page, account.password);

  await expect(shown(page, words.failed)).toBeVisible();
  expect(sent).toHaveLength(1);
  await expect(page).toHaveTitle(errorTitle(words.title));
  await expect(passwordField(page)).toHaveValue("");
  expect(await sessionCookie(context), "still logged in").toBeDefined();
  await page.unrouteAll({ behavior: "wait" });
  await expectLoginWorks(browser, account);
  await confirmDeletion(page, account.password);
  await expectDeleted(page);
});

test("US1-AS2 when only the answer is lost, a second try leads to the login page", async ({
  page,
  context,
  browser,
}) => {
  const account = await onDeletePage(page, browser);
  const cookies = await context.cookies();
  // The deletion happens, but its answer never arrives.
  await page.route("**/account/delete**", async (route) => {
    if (route.request().method() !== "POST") return route.fallback();
    await route.fetch({ maxRedirects: 0 });
    await route.abort("connectionreset");
  });
  await confirmDeletion(page, account.password);
  await expect(shown(page, words.failed)).toBeVisible();
  await page.unrouteAll({ behavior: "wait" });
  // A browser that got no answer still has its cookie.
  await context.addCookies(cookies);

  await confirmDeletion(page, account.password);

  await expectAskedToLogIn(page);
  await expectLoginRefused(browser, account, words.invalidCredentials);
  await waitForDeletionEmail(account.email);
});
