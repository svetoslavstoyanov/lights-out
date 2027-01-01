import {
  ageBox,
  acceptBox,
  button,
  confirmWith,
  emailField,
  errorTitle,
  expectAccountPage,
  fillSignUp,
  heading,
  logIn,
  nameField,
  newDetails,
  open,
  pageTitle,
  passwordField,
  signUp,
  signUpForLink,
  text,
} from "../support/accounts.ts";
import { expect, test } from "../support/connection.ts";
import { productName, shown, supportEmail } from "../support/status.ts";
import { waitForEmails } from "../support/mail.ts";

// User story 1 of specs/002-accounts, as a visitor meets it: the main path and the main error.
// The API tests cover the rules.

test.describe.configure({ timeout: 60_000 });

test("US1-AS1 US1-AS2 a visitor signs up, confirms with the link of the email and the password, and logs in", async ({
  page,
}) => {
  const details = newDetails();
  const confirmLink = await signUpForLink(page, details);
  await expect(page).toHaveURL(/\/sign-up\/sent$/);
  await expect(page).toHaveTitle(pageTitle(text.checkEmailTitle));
  await expect(shown(page, text.sentText)).toBeVisible();
  const [email] = await waitForEmails(details.email);
  expect(email.subject).toBe(text.confirmTitle);
  expect(email.from).toEqual({ name: productName(), address: supportEmail() });

  await open(page, confirmLink, text.confirmTitle);
  await confirmWith(page, details.password);
  await expect(heading(page)).toHaveText(text.logInTitle);
  await expect(shown(page, text.confirmed)).toBeVisible();

  await logIn(page, details);
  await expectAccountPage(page, details);
});

test("US1-AS5 a taken display name is shown at its field, and only the password is lost", async ({
  page,
}) => {
  const first = newDetails();
  await signUp(page, first);

  const second = { ...newDetails(), displayName: first.displayName };
  await open(page, "/sign-up", text.signUpTitle);
  await fillSignUp(page, second);
  await button(page, text.signUp).click();

  await expect(nameField(page)).toHaveAccessibleDescription(new RegExp(text.nameTaken));
  await expect(shown(page, text.validationFailed)).toBeVisible();
  await expect(page).toHaveTitle(errorTitle(text.signUpTitle));
  await expect(emailField(page)).toHaveValue(second.email);
  await expect(nameField(page)).toHaveValue(second.displayName);
  await expect(ageBox(page)).toBeChecked();
  await expect(acceptBox(page)).toBeChecked();
  await expect(passwordField(page)).toHaveValue("");
  expect(await page.content()).not.toContain(second.password);
});
