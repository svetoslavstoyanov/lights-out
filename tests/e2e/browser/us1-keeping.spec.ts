import { type Page } from "@playwright/test";
import {
  acceptBox,
  ageBox,
  button,
  confirmWith,
  emailField,
  errorTitle,
  fillSignUp,
  heading,
  main,
  nameField,
  newDetails,
  open,
  passwordField,
  randomHex,
  signUpForLink,
  text,
} from "../support/accounts.ts";
import { openWithoutScriptsYet } from "../support/checks.ts";
import { connectionHeaders, expect, test } from "../support/connection.ts";
import { newEmail, waitForEmails } from "../support/mail.ts";
import { shown } from "../support/status.ts";

// What a visitor typed is not lost (US1-AS5): before the scripts of a page have loaded, when the
// browser loses its connection, and when a limit of FR-010 is reached.

/** The button that shows the password is there only once the scripts have started the page. */
const showButton = (page: Page) => button(page, text.showPassword);

test("US1-AS5 what was typed into the sign-up form before the scripts had loaded is kept and sent", async ({
  page,
}) => {
  const details = newDetails();
  const release = await openWithoutScriptsYet(page, "/sign-up");
  await fillSignUp(page, details);
  await expect(showButton(page), "the page has not started yet").toHaveCount(0);

  release();
  await expect(showButton(page)).toBeVisible();

  await expect(emailField(page)).toHaveValue(details.email);
  await expect(passwordField(page)).toHaveValue(details.password);
  await expect(nameField(page)).toHaveValue(details.displayName);
  await expect(ageBox(page)).toBeChecked();
  await expect(acceptBox(page)).toBeChecked();
  await button(page, text.signUp).click();
  await expect(heading(page)).toHaveText(text.checkEmailTitle);
  await waitForEmails(details.email);
});

test("US1-AS2 a password typed before the scripts had loaded is kept and confirms", async ({
  page,
}) => {
  const details = newDetails();
  const confirmLink = await signUpForLink(page, details);
  const release = await openWithoutScriptsYet(page, confirmLink);
  await passwordField(page).fill(details.password);
  await expect(showButton(page)).toHaveCount(0);

  release();
  await expect(showButton(page)).toBeVisible();

  await expect(passwordField(page)).toHaveValue(details.password);
  await button(page, text.confirm).click();
  await expect(shown(page, text.confirmed)).toBeVisible();
});

test("US1-AS4 an address typed before the scripts had loaded is kept and sent", async ({
  page,
}) => {
  const email = newEmail();
  const release = await openWithoutScriptsYet(page, "/confirm-email/new");
  await emailField(page).fill(email);
  const loaded = page.waitForLoadState("networkidle");
  release();
  await loaded;

  await expect(emailField(page)).toHaveValue(email);
  await button(page, text.sendNewLink).click();
  await expect(shown(page, text.newLinkSent)).toBeVisible();
  await expect(emailField(page)).toHaveValue(email);
});

test("US1-AS5 a lost connection keeps the whole sign-up form, which can then be sent", async ({
  page,
  context,
}) => {
  const details = newDetails();
  await open(page, "/sign-up", text.signUpTitle);
  await fillSignUp(page, details);
  await context.setOffline(true);
  await button(page, text.signUp).click();

  await expect(shown(page, text.unreachable)).toBeVisible();
  await expect(page).toHaveTitle(errorTitle(text.signUpTitle));
  await expect(emailField(page)).toHaveValue(details.email);
  // Nothing reached the server, so also the password is still there.
  await expect(passwordField(page)).toHaveValue(details.password);
  await expect(nameField(page)).toHaveValue(details.displayName);
  await expect(ageBox(page)).toBeChecked();
  await expect(acceptBox(page)).toBeChecked();

  await context.setOffline(false);
  await button(page, text.signUp).click();
  await expect(heading(page)).toHaveText(text.checkEmailTitle);
  await waitForEmails(details.email);
});

test("US1-AS2 a lost connection keeps the password, and the link can then be confirmed", async ({
  page,
  context,
}) => {
  const details = newDetails();
  await open(page, await signUpForLink(page, details), text.confirmTitle);
  await context.setOffline(true);
  await confirmWith(page, details.password);

  await expect(shown(page, text.unreachable)).toBeVisible();
  await expect(passwordField(page)).toHaveValue(details.password);

  await context.setOffline(false);
  await button(page, text.confirm).click();
  await expect(shown(page, text.confirmed)).toBeVisible();
});

test("US1-AS4 a lost connection keeps the address of a request for a new link", async ({
  page,
  context,
}) => {
  const email = newEmail();
  await open(page, "/confirm-email/new", text.newLinkTitle);
  await emailField(page).fill(email);
  await context.setOffline(true);
  await button(page, text.sendNewLink).click();

  await expect(shown(page, text.unreachable)).toBeVisible();
  await expect(emailField(page)).toHaveValue(email);
  await expect(shown(page, text.newLinkSent)).toHaveCount(0);

  await context.setOffline(false);
  await button(page, text.sendNewLink).click();
  await expect(shown(page, text.newLinkSent)).toBeVisible();
});

// FR-010: the limits of one connection. Each test has its own address, so no other test notices.

const waitMessage = /^Too many attempts\. Please try again in \d+ minutes?\.$/;

/** Sends a form as a browser without scripts would, from the address of this test. */
async function post(
  page: Page,
  baseURL: string,
  path: string,
  form: Record<string, string>,
): Promise<number> {
  const response = await page.request.post(path, {
    form,
    headers: { origin: baseURL, accept: "text/html" },
    maxRedirects: 0,
  });
  return response.status();
}

test("FR-010 after 10 sign-ups from one connection, the page says when to try again and keeps the rest", async ({
  page,
  baseURL,
}) => {
  await open(page, "/sign-up", text.signUpTitle);
  const hidden = (name: string) => page.locator(`input[name=${name}]`).inputValue();
  const versions = {
    termsVersion: await hidden("termsVersion"),
    privacyVersion: await hidden("privacyVersion"),
  };
  for (let sent = 0; sent < 10; sent++) {
    const details = newDetails();
    const status = await post(page, baseURL!, "/sign-up", {
      ...versions,
      ...details,
      isAtLeast16: "on",
      accepted: "on",
    });
    expect(status, `sign-up ${sent + 1}`).toBe(303);
  }

  const details = newDetails();
  await fillSignUp(page, details);
  await button(page, text.signUp).click();

  await expect(main(page).getByText(waitMessage)).toBeVisible();
  await expect(page).toHaveTitle(errorTitle(text.signUpTitle));
  await expect(emailField(page)).toHaveValue(details.email);
  await expect(nameField(page)).toHaveValue(details.displayName);
  await expect(ageBox(page)).toBeChecked();
  await expect(acceptBox(page)).toBeChecked();
  await expect(passwordField(page)).toHaveValue("");
  await expect(passwordField(page)).toHaveAccessibleDescription(new RegExp(text.passwordAgain));
});

test("FR-010 after 10 requests for a new link from one connection, the page says when to try again", async ({
  page,
  baseURL,
}) => {
  await open(page, "/confirm-email/new", text.newLinkTitle);
  for (let sent = 0; sent < 10; sent++) {
    const email = `none-${randomHex()}@test.example`;
    const status = await post(page, baseURL!, "/confirm-email/new", { email });
    expect(status, `request ${sent + 1}`).toBe(200);
  }

  const email = newEmail();
  await emailField(page).fill(email);
  await button(page, text.sendNewLink).click();

  await expect(main(page).getByText(waitMessage)).toBeVisible();
  await expect(emailField(page)).toHaveValue(email);
  await expect(shown(page, text.newLinkSent)).toHaveCount(0);
});

test("FR-010 after 30 password attempts from one connection, confirming says when to try again", async ({
  page,
  baseURL,
}) => {
  const details = newDetails();
  const confirmLink = await signUpForLink(page, details);
  // Entering the password to confirm counts as a login attempt, so logins use up the same limit.
  // Each with another address, so that no address is locked.
  for (let sent = 0; sent < 30; sent++) {
    const form = { email: newEmail(), password: `not-the-password-${sent}` };
    expect(await post(page, baseURL!, "/log-in", form), `attempt ${sent + 1}`).toBe(401);
  }

  await open(page, confirmLink, text.confirmTitle);
  await confirmWith(page, details.password);

  await expect(main(page).getByText(waitMessage)).toBeVisible();
  await expect(page).toHaveTitle(errorTitle(text.confirmTitle));
  await expect(passwordField(page)).toHaveValue("");

  // The refusal did not use up the link: from another connection it confirms the account.
  await page.setExtraHTTPHeaders(connectionHeaders());
  await open(page, confirmLink, text.confirmTitle);
  await confirmWith(page, details.password);
  await expect(shown(page, text.confirmed)).toBeVisible();
});
