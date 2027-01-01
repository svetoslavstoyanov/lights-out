import { type Page } from "@playwright/test";
import {
  button,
  createAccount,
  errorTitle,
  expectAccountPage,
  link,
  logInToAccount,
  main,
  newName,
  open,
  text,
} from "../support/accounts.ts";
import { expect, test } from "../support/connection.ts";
import { formOf, sendFromOtherWebsite } from "../support/other-website.ts";
import { shown, value } from "../support/status.ts";

// User story 3 of specs/003-profile-account-deletion, as a player meets it: the main path, the main
// error and a form of another website. The field codes, the records, the limit and two players who
// take one name at once are in the API tests.

test.describe.configure({ timeout: 90_000 });
// A control that is missing fails the test soon, and not only at the end of its time.
test.use({ actionTimeout: 10_000 });

const title = "Change your display name";
const nameInput = (page: Page) => main(page).getByLabel("Display name", { exact: true });
const openChange = (page: Page) => open(page, "/account/display-name", title);

/** Types a name into the form that is open and sends it. */
async function send(page: Page, name: string): Promise<void> {
  await nameInput(page).fill(name);
  await button(page, "Save new name").click();
}

async function expectSaved(page: Page, name: string): Promise<void> {
  await expect(shown(page, "Your display name was saved.")).toBeVisible();
  await expect(page).toHaveURL("/account?done=name");
  await expect(value(main(page), "Display name")).toHaveText(name);
}

test("US3-AS1 a free name is saved and shown in place of the old one", async ({
  page,
  browser,
}) => {
  const account = await createAccount(browser);
  const next = newName();
  await logInToAccount(page, account);
  await link(page, "Change display name").click();
  await expect(nameInput(page)).toHaveValue(account.displayName);

  await send(page, next);

  await expectSaved(page, next);
  expect(await page.content(), "the old name").not.toContain(account.displayName);
  await openChange(page);
  await expect(nameInput(page)).toHaveValue(next);
});

test("US3-AS2 the name of another player is refused at the field and stays typed", async ({
  page,
  browser,
}) => {
  const account = await createAccount(browser);
  const another = await createAccount(browser);
  await logInToAccount(page, account);
  await openChange(page);
  const typed = another.displayName.toLowerCase();

  await send(page, typed);

  await expect(nameInput(page)).toHaveAccessibleDescription(
    /This display name is already taken\. Please choose another one\./,
  );
  await expect(nameInput(page)).toHaveAttribute("aria-invalid", "true");
  await expect(shown(page, text.validationFailed)).toBeVisible();
  await expect(page).toHaveTitle(errorTitle(title));
  await expect(nameInput(page)).toHaveValue(typed);
  await open(page, "/account", "Your account");
  await expectAccountPage(page, account);
});

// ---------------------------------------------------------------------------------------------
// Another website (FR-001, SC-003)

test("US3-AS1 a name change sent from another website is refused and changes nothing", async ({
  page,
  browser,
}) => {
  const account = await createAccount(browser);
  await logInToAccount(page, account);
  // The page is opened first: the app refuses such a form also for a page that does not exist.
  await openChange(page);
  const next = newName();
  await nameInput(page).fill(next);
  const form = await formOf(page);
  expect(form.fields.map(([, one]) => one)).toContain(next);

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
  await send(page, next);
  await expectSaved(page, next);
});
