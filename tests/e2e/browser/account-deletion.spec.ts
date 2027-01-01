import { type Browser, type BrowserContext, type Page } from "@playwright/test";
import {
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
  open,
  newPassword,
  passwordField,
  text,
  askedToLogIn,
} from "../support/accounts.ts";
import { expect, test } from "../support/connection.ts";
import { emailsTo, linksIn } from "../support/mail.ts";
import { formOf, sendFromOtherWebsite } from "../support/other-website.ts";
import { shown } from "../support/status.ts";

// User story 1 of specs/003-profile-account-deletion, as a player meets it: the main path, the main
// error, a form of another website and what the privacy policy says. The order of the checks, the
// records and what is left in the database are in the API tests.

test.describe.configure({ timeout: 90_000 });
// A control that is missing fails the test soon, and not only at the end of its time.
test.use({ actionTimeout: 10_000 });

const words = {
  title: "Delete your account",
  warning: "This deletes your account at once. You cannot undo it.",
  submit: "Delete my account",
  wrongPassword: "This is not your password. Please check it and try again.",
  deletedTitle: "Your account was deleted",
  accountLink: "Delete account",
  emailSubject: "Your account was deleted",
};

const sessionCookie = async (context: BrowserContext) =>
  (await context.cookies()).find((cookie) => cookie.name === "session");

/** Types the password into the form that is open, and sends it. */
async function confirmDeletion(page: Page, password: string): Promise<void> {
  await passwordField(page).fill(password);
  await button(page, words.submit).click();
}

async function expectDeleted(page: Page): Promise<void> {
  await expect(heading(page)).toHaveText(words.deletedTitle);
  await expect(page).toHaveURL("/account-deleted");
}

/** A new, confirmed player who is logged in and has the deletion page open. */
async function onDeletePage(page: Page, browser: Browser): Promise<Details> {
  const account = await createAccount(browser);
  await logInToAccount(page, account);
  await open(page, "/account/delete", words.title);
  return account;
}

const deletionEmails = async (address: string) =>
  (await emailsTo(address)).filter((email) => email.subject === words.emailSubject);

test("US1-AS1 US1-AS2 US1-AS4 a player deletes the account with the password, which ends every session", async ({
  page,
  context,
  browser,
}) => {
  const account = await createAccount(browser);
  await logInToAccount(page, account, { stay: true });
  const other = await logInElsewhere(browser, account);
  const oldCookies = await context.cookies();
  await link(page, words.accountLink).click();
  await expect(shown(page, words.warning)).toBeVisible();
  await expect(main(page).getByRole("heading", { level: 2 })).toHaveText([
    "What we delete now",
    "What we keep for a while",
  ]);

  await confirmDeletion(page, account.password);

  await expectDeleted(page);
  expect(await sessionCookie(context), "the cookie is removed").toBeUndefined();
  await other.page.reload({ waitUntil: "networkidle" });
  await expect(other.page).toHaveURL(askedToLogIn);
  await other.context.close();
  // A copy of the old cookie does not work either.
  await context.addCookies(oldCookies);
  await page.goto("/account", { waitUntil: "networkidle" });
  await expect(page).toHaveURL(askedToLogIn);
  // The old details now get the answer that any wrong details get.
  await context.clearCookies();
  await logIn(page, account);
  await expect(shown(page, text.wrongDetails)).toBeVisible();
  await expect(heading(page)).toHaveText("Log in");
  expect(await sessionCookie(context), "no session").toBeUndefined();

  await expect
    .poll(async () => (await deletionEmails(account.email)).length, { timeout: 30_000 })
    .toBe(1);
  const [email] = await deletionEmails(account.email);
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

  // The description of the field also holds its hint.
  await expect(passwordField(page)).toHaveAccessibleDescription(/This is not your password\./);
  await expect(shown(page, text.validationFailed)).toBeVisible();
  await expect(page).toHaveTitle(errorTitle(words.title));
  await expect(passwordField(page)).toHaveValue("");
  expect(await page.content()).not.toContain(wrong);
  await open(page, "/account", "Your account");
  await expectAccountPage(page, account);
  expect(await deletionEmails(account.email)).toEqual([]);
});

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
  await open(page, "/account", "Your account");
  await expectAccountPage(page, account);

  // Our own page sends the same form with success, so only its origin was the reason.
  await open(page, "/account/delete", words.title);
  await confirmDeletion(page, account.password);
  await expectDeleted(page);
});

// ---------------------------------------------------------------------------------------------
// The privacy policy (FR-012, "Privacy policy" in contracts/web.md)

/** Whether one of the texts has all of these. */
const some = (texts: string[], ...patterns: RegExp[]) =>
  texts.some((one) => patterns.every((pattern) => pattern.test(one)));

const says = (fact: string, found: boolean) => expect.soft(found, fact).toBe(true);

/** "changes a password", "resets or changes a password", "a password change" and the like. */
const passwordChange =
  /chang\w* (or reset\w* )?(a|the|their|your|its) password|reset\w* or chang\w* (a|the|their|your) password|password change/i;

/** "changes a display name", "changes a password or display name", "name changes" and the like. */
const nameChange = /chang\w*[^.]{0,60}display name|display name[^.]{0,40}chang|name chang/i;

test("FR-012 the privacy policy says what a deletion removes, what is kept and for how long", async ({
  page,
}) => {
  await open(page, "/privacy", "Privacy policy");
  const paragraphs = await main(page).locator("section p").allInnerTexts();
  const sections = await main(page).locator("section").allInnerTexts();

  says(
    "a player can delete the account on the account page",
    paragraphs.some(
      (one) =>
        /delet/i.test(one) &&
        /account page|page of your account|[“"]Delete account[”"]|yourself/i.test(one) &&
        !/cannot|can’t|can't|ask us/i.test(one),
    ),
  );
  says(
    "the email address, display name and password are removed at once",
    some(
      sections,
      /delet|remov/i,
      /at once|immediately|right away|straight away/i,
      /email address/i,
      /display name/i,
      /password/i,
    ),
  );
  says(
    "security records with IP addresses stay until 90 days, without the account",
    some(paragraphs, /90 days/, /delet/i, /no longer linked|not linked|without .{0,20}account/i) &&
      some(sections, /IP address/i, /90 days/),
  );
  says(
    "the limits of emails to an address stay for about an hour",
    some(paragraphs, /emails? to /i, /(about|around|up to|for) (an|one) hour/i),
  );
  says(
    "the ID and the time of deletion of an account are kept for 30 days",
    some(paragraphs, /\bID\b/, /30 days/, /delet/i, /\btime\b|\bwhen\b/i),
  );
  says("why the ID is kept: for backups", some(sections, /\bID\b/, /30 days/, /backup/i));
  says(
    "backups may hold the data for up to 30 days",
    some(
      paragraphs,
      /30 days/,
      /backups?[^.]*(hold|contain|data|information)|(hold|contain|data|information)[^.]*backup/i,
    ),
  );
  says(
    "an entered current password counts like a login",
    some(
      paragraphs,
      /password/i,
      /\blog(ging)? in\b|\blog-?in\b/i,
      /wrong|count|lock|note the time/i,
      /delet\w* (an|the|your|their) account|to delete it\b|account deletion|current password/i,
    ),
  );
  says("a deletion is among what is recorded", some(paragraphs, /we record/i, /delet/i));
  for (const gone of [
    /cannot delete (your|the) account|can.t delete (your|the) account/i,
    /ask us to delete/i,
    /until you ask us/i,
  ]) {
    expect.soft(paragraphs.join("\n"), "a sentence that is no longer true").not.toMatch(gone);
  }
  says(
    "a password change ends the other sessions",
    some(paragraphs, /session/i, /password/i, /chang/i, /other|another|elsewhere/i),
  );
  says(
    "a password change is among what is recorded",
    some(paragraphs, /we record/i, passwordChange),
  );
  says(
    "the current password entered for a change counts towards the lock",
    some(paragraphs, /current password/i, /lock/i, /chang/i),
  );
  const sentences = paragraphs.flatMap((one) => one.split(/(?<=\.)\s+/));

  says("a name change is among what is recorded", some(sentences, /we record/i, nameChange));
  says(
    "a record never contains a display name",
    some(sentences, /record/i, /\b(never|no|not)\b/i, /contain|include/i, /display name/i),
  );
  says(
    "name changes are counted for each account, to limit them",
    some(paragraphs, /count|limit/i, nameChange, /account/i, /hour/i),
  );
  says(
    "the account ID in that count stays in memory for up to an hour after a deletion",
    some(paragraphs, /\bID\b/, /memory/i, /hour/i, /delet/i),
  );
});
