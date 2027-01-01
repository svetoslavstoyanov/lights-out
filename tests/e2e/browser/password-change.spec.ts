import { type BrowserContext, type Page } from "@playwright/test";
import {
  button,
  createAccount,
  errorTitle,
  expectAccountPage,
  logIn,
  logInElsewhere,
  logInToAccount,
  main,
  newPassword,
  open,
  text,
  askedToLogIn,
} from "../support/accounts.ts";
import { expect, test } from "../support/connection.ts";
import { waitForEmails } from "../support/mail.ts";
import { formOf, sendFromOtherWebsite } from "../support/other-website.ts";
import { shown } from "../support/status.ts";

// User story 2 of specs/003-profile-account-deletion, as a player meets it: the main path, the main
// error and a form of another website. The field codes, the records and what is left in the
// database are in the API tests.

test.describe.configure({ timeout: 90_000 });
// A control that is missing fails the test soon, and not only at the end of its time.
test.use({ actionTimeout: 10_000 });

const words = {
  title: "Change your password",
  wrongCurrent: "This is not your current password. Please check it and try again.",
  changed: "Your password was changed. Your other devices are logged out.",
};

const currentField = (page: Page) => main(page).getByLabel("Current password", { exact: true });
const newField = (page: Page) => main(page).getByLabel("New password", { exact: true });
const openChange = (page: Page) => open(page, "/account/password", words.title);

const sessionCookie = async (context: BrowserContext) =>
  (await context.cookies()).find((cookie) => cookie.name === "session");

async function send(page: Page, current: string, next: string): Promise<void> {
  await currentField(page).fill(current);
  await newField(page).fill(next);
  await button(page, "Save new password").click();
}

async function expectChanged(page: Page): Promise<void> {
  await expect(shown(page, words.changed)).toBeVisible();
  await expect(page).toHaveURL("/account?done=password");
}

test("US2-AS1 a change keeps this browser logged in with a new key, ends all other sessions and tells the player by email", async ({
  page,
  context,
  browser,
}) => {
  const account = await createAccount(browser);
  const password = newPassword();
  await logInToAccount(page, account, { stay: true });
  const other = await logInElsewhere(browser, account);
  const oldKey = (await sessionCookie(context))!.value;

  await openChange(page);
  await send(page, account.password, password);
  await expectChanged(page);

  const cookie = (await sessionCookie(context))!;
  expect(cookie.value === oldKey, "the same key as before").toBe(false);
  expect(cookie).toMatchObject({ httpOnly: true, sameSite: "Lax", path: "/" });
  const days = (cookie.expires - Date.now() / 1000) / 86_400;
  expect(days, "days that the browser keeps the cookie").toBeGreaterThan(399);
  await other.page.reload({ waitUntil: "networkidle" });
  await expect(other.page).toHaveURL(askedToLogIn);
  await logIn(other.page, { ...account, password });
  await expectAccountPage(other.page, account);
  await other.context.close();
  // The confirmation of the sign-up and the notice.
  const [notice] = await waitForEmails(account.email, 2);
  expect(notice.subject).toBe("Your password was changed");
  expect(notice.text).not.toContain(password);
});

test("US2-AS2 a wrong current password is shown at its field and changes nothing", async ({
  page,
  browser,
}) => {
  const account = await createAccount(browser);
  await logInToAccount(page, account);
  await openChange(page);
  const current = newPassword();
  const next = newPassword();

  await send(page, current, next);

  await expect(currentField(page)).toHaveAccessibleDescription(words.wrongCurrent);
  await expect(shown(page, text.validationFailed)).toBeVisible();
  await expect(page).toHaveTitle(errorTitle(words.title));
  await expect(currentField(page)).toHaveValue("");
  await expect(newField(page)).toHaveValue("");
  const content = await page.content();
  expect(content).not.toContain(current);
  expect(content).not.toContain(next);
  // The old password still works.
  await page.context().clearCookies();
  await logInToAccount(page, account);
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
  await currentField(page).fill(account.password);
  await newField(page).fill(password);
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
  await open(page, "/account", "Your account");
  await expectAccountPage(page, account);

  // Our own page sends the same form with success, so only its origin was the reason.
  await openChange(page);
  await send(page, account.password, password);
  await expectChanged(page);
});
