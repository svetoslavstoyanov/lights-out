import { type Page } from "@playwright/test";
import {
  askForResetLink,
  button,
  createAccount,
  emailField,
  heading,
  link,
  logIn,
  logInToAccount,
  main,
  newPassword,
  open,
  askedToLogIn,
} from "../support/accounts.ts";
import { bannerLink } from "../support/checks.ts";
import { expect, test } from "../support/connection.ts";
import { linkTo, waitForEmails } from "../support/mail.ts";
import { shown } from "../support/status.ts";

// User story 3 of specs/002-accounts, as a player meets it: the main path, the main error and what
// only a browser can show. The browser cannot move the clock of the app, so the hour of a link is
// in the API tests.

test.describe.configure({ timeout: 60_000 });
// A control that is missing fails the test soon, and not only at the end of its time.
test.use({ actionTimeout: 10_000 });

const newPasswordInput = (page: Page) => main(page).getByLabel("New password", { exact: true });

/** Types a new password into the form of a reset link and sends it. */
async function save(page: Page, password: string): Promise<void> {
  await newPasswordInput(page).fill(password);
  await button(page, "Save new password").click();
  await expect(heading(page)).toHaveText("Log in");
  await expect(page).toHaveURL("/log-in?done=reset");
}

test("US3-AS1 US3-AS2 US3-AS3 a player who forgot the password sets a new one and is told by email", async ({
  page,
  context,
  browser,
}) => {
  const account = await createAccount(browser);
  await open(page, "/log-in", "Log in");
  await link(page, "Forgot your password?").click();
  await expect(heading(page)).toHaveText("Reset your password");
  await emailField(page).fill(account.email);
  await button(page, "Send reset email").click();
  await expect(main(page)).toContainText("If an account uses this email address");

  // The confirmation of the sign-up, and this one.
  const [sent] = await waitForEmails(account.email, 2);
  await open(page, linkTo(sent, "/reset-password"), "Set a new password");
  const password = newPassword();
  await save(page, password);
  await expect(shown(page, "Your password was changed. You can now log in.")).toBeVisible();
  expect((await context.cookies()).filter((one) => one.name === "session")).toEqual([]);

  const [notice] = await waitForEmails(account.email, 3);
  expect(notice.subject).toBe("Your password was changed");
  linkTo(notice, "/forgot-password");
  expect(notice.text).not.toContain(password);

  await logIn(page, { email: account.email, password });
  await expect(heading(page)).toHaveText("Your account");
});

test("US3-AS2 a used link says so and cannot set another password", async ({ page, browser }) => {
  const account = await createAccount(browser);
  const resetLink = await askForResetLink(browser, account.email);
  await open(page, resetLink, "Set a new password");
  await save(page, newPassword());

  await page.goto(resetLink, { waitUntil: "networkidle" });
  await expect(heading(page)).toHaveText("This link does not work");
  await expect(main(page)).toContainText("already been used");
  await expect(main(page).locator("input, button")).toHaveCount(0);
});

test("US3-AS2 after a reset, neither the back button nor the account's address shows the account", async ({
  page,
  browser,
}) => {
  const account = await createAccount(browser);
  await logInToAccount(page, account);
  // The link of the email opens in the tab that showed the account.
  await open(page, await askForResetLink(browser, account.email), "Set a new password");
  await save(page, newPassword());

  // Back over the reset page and the login, to where the account was shown.
  await expect(async () => {
    // The browser can refuse to show an earlier answer to a form again, which is as good.
    await page.goBack({ waitUntil: "networkidle" }).catch(() => {});
    await expect(page.locator("body")).not.toContainText(account.email, { timeout: 500 });
    await expect(page).toHaveURL(askedToLogIn, { timeout: 500 });
  }).toPass({ timeout: 15_000 });

  await expect(bannerLink(page, "Log in")).toBeVisible();
  await expect(bannerLink(page, "Account")).toHaveCount(0);
  await page.goto("/account", { waitUntil: "networkidle" });
  await expect(page).toHaveURL(askedToLogIn);
  await expect(page.locator("body")).not.toContainText(account.email);
});
