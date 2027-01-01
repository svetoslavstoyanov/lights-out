import { join } from "node:path";
import { type Browser, type BrowserContext, type Page } from "@playwright/test";
import { repositoryRoot } from "./commands.ts";
import { connectionHeaders, expect } from "./connection.ts";
import { readSetting } from "./instance.ts";
import { emailsTo, linksIn, linkTo, newEmail, waitForEmails } from "./mail.ts";
import { productName, value } from "./status.ts";

// The pages of user story 1 of specs/002-accounts as a visitor finds them, with the texts of
// "Pages of user story 1" in plan.md, and logging in with those of user story 2.

export const text = {
  signUpTitle: "Sign up",
  email: "Email address",
  password: "Password",
  displayName: "Display name",
  age: "I am at least 16 years old.",
  accept: "I accept the terms of use and the privacy policy.",
  signUp: "Sign up",
  showPassword: "Show password",
  logIn: "Log in",
  checkEmailTitle: "Check your email",
  sentText:
    "We are sending an email to the address that you entered. It tells you what to do next.",
  signUpAgain: "Sign up again",
  askNew: "Ask for a new link",
  confirmTitle: "Confirm your email address",
  confirm: "Confirm email address",
  newLinkTitle: "Get a new confirmation link",
  sendNewLink: "Send a new link",
  logInTitle: "Log in",
  confirmed: "Your email address is confirmed. You can now log in.",
  validationFailed: "Some details need a change. Please check them and try again.",
  nameTaken: "This display name is already taken. Please choose another one.",
  wrongDetails:
    "The email address or password is wrong, or the email address is not confirmed yet. Please check what you typed and try again.",
};

export const pageTitle = (title: string) => `${title} - ${productName()}`;
export const errorTitle = (title: string) => `Error: ${title} - ${productName()}`;

export function productDomain(): string {
  const domain =
    process.env.PRODUCT_DOMAIN ?? readSetting(join(repositoryRoot, ".env"), "PRODUCT_DOMAIN");
  if (!domain) throw new Error("PRODUCT_DOMAIN is not set");
  return domain;
}

export interface Details {
  email: string;
  password: string;
  displayName: string;
}

const randomHex = () => crypto.randomUUID().replaceAll("-", "");
export const newPassword = () => `pw-${crypto.randomUUID()}`;
export const newName = () => `P${randomHex().slice(0, 15)}`;
export const newDetails = (email = newEmail()): Details => ({
  email,
  password: newPassword(),
  displayName: newName(),
});

export const main = (page: Page) => page.getByRole("main");
export const heading = (page: Page) => page.getByRole("heading", { level: 1 });
export const link = (page: Page, name: string) =>
  main(page).getByRole("link", { name, exact: true });
export const button = (page: Page, name: string) =>
  main(page).getByRole("button", { name, exact: true });
export const emailField = (page: Page) => main(page).getByLabel(text.email, { exact: true });
export const passwordField = (page: Page) => main(page).getByLabel(text.password, { exact: true });
export const nameField = (page: Page) => main(page).getByLabel(text.displayName, { exact: true });
export const ageBox = (page: Page) => main(page).getByRole("checkbox", { name: text.age });
export const acceptBox = (page: Page) => main(page).getByRole("checkbox", { name: text.accept });

/** The login page that a private page leads to, with the way back written in either form. */
export const askedToLogIn = /\/log-in\?next=(%2F|\/)account$/;

/**
 * Opens a page and waits until it can be used. A page that does not exist fails here at once,
 * and not at the first field that is missing.
 */
export async function open(page: Page, path: string, title: string) {
  const response = (await page.goto(path, { waitUntil: "networkidle" }))!;
  expect(response.status(), `status of ${new URL(response.url()).pathname}`).toBe(200);
  await expect(heading(page)).toHaveText(title);
  return response;
}

export async function fillSignUp(page: Page, details: Details): Promise<void> {
  await emailField(page).fill(details.email);
  await passwordField(page).fill(details.password);
  await nameField(page).fill(details.displayName);
  await ageBox(page).check();
  await acceptBox(page).check();
}

export async function signUp(page: Page, details: Details): Promise<void> {
  await open(page, "/sign-up", text.signUpTitle);
  await fillSignUp(page, details);
  await button(page, text.signUp).click();
  await expect(heading(page)).toHaveText(text.checkEmailTitle);
}

/** Signs up and returns the confirmation link of the email that follows. */
export async function signUpForLink(page: Page, details: Details, count = 1): Promise<string> {
  await signUp(page, details);
  const [email] = await waitForEmails(details.email, count);
  return linkTo(email, "/confirm-email");
}

export async function confirmWith(page: Page, password: string): Promise<void> {
  await passwordField(page).fill(password);
  await button(page, text.confirm).click();
}

/**
 * A confirmed account, made as a visitor makes it: sign-up, email and password. It uses a browser
 * of its own with its own connection, so the test's pages and limits stay as they were.
 */
export async function createAccount(browser: Browser, details = newDetails()): Promise<Details> {
  const context = await browser.newContext({ extraHTTPHeaders: connectionHeaders() });
  try {
    const page = await context.newPage();
    await page.goto(await signUpForLink(page, details), { waitUntil: "networkidle" });
    await confirmWith(page, details.password);
    await expect(heading(page)).toHaveText(text.logInTitle);
  } finally {
    await context.close();
  }
  return details;
}

export const stayBox = (page: Page) =>
  main(page).getByRole("checkbox", { name: "Stay logged in", exact: true });
export const logInButton = (page: Page) => button(page, text.logIn);

export async function fillLogIn(
  page: Page,
  { email, password }: { email: string; password: string },
  { stay = false } = {},
): Promise<void> {
  await emailField(page).fill(email);
  await passwordField(page).fill(password);
  if (stay) await stayBox(page).check();
}

/** Fills in the login form of the page that is open, and sends it. */
export async function logIn(
  page: Page,
  details: { email: string; password: string },
  options: { stay?: boolean } = {},
): Promise<void> {
  await fillLogIn(page, details, options);
  await logInButton(page).click();
}

export async function expectAccountPage(page: Page, details: Details): Promise<void> {
  await expect(heading(page)).toHaveText("Your account");
  expect(new URL(page.url()).pathname).toBe("/account");
  await expect(value(main(page), text.displayName)).toHaveText(details.displayName);
  await expect(value(main(page), text.email)).toHaveText(details.email);
}

/** From the login page to the account page, for a player from `createAccount`. */
export async function logInToAccount(page: Page, details: Details, { stay = false } = {}) {
  await open(page, "/log-in", text.logInTitle);
  await logIn(page, details, { stay });
  await expectAccountPage(page, details);
}

/**
 * The same player logged in once more, in a second browser with its own connection. The caller
 * closes the context.
 */
export async function logInElsewhere(
  browser: Browser,
  details: Details,
  { stay = false } = {},
): Promise<{ page: Page; context: BrowserContext }> {
  const context = await browser.newContext({ extraHTTPHeaders: connectionHeaders() });
  const page = await context.newPage();
  await logInToAccount(page, details, { stay });
  return { page, context };
}

/** Runs `use` with a page of another browser, which has its own connection and limits. */
export async function inOwnBrowser(
  browser: Browser,
  use: (page: Page) => Promise<void>,
): Promise<void> {
  const context = await browser.newContext({ extraHTTPHeaders: connectionHeaders() });
  try {
    await use(await context.newPage());
  } finally {
    await context.close();
  }
}

/** Asks for a password reset and returns the link of the email. */
export async function askForResetLink(browser: Browser, email: string): Promise<string> {
  await inOwnBrowser(browser, async (page) => {
    await open(page, "/forgot-password", "Reset your password");
    await emailField(page).fill(email);
    await button(page, "Send reset email").click();
    await expect(main(page)).toContainText("If an account uses this email address");
  });
  const resetLinks = async () =>
    (await emailsTo(email))
      .flatMap(linksIn)
      .filter((found) => found.pathname === "/reset-password");
  await expect
    .poll(async () => (await resetLinks()).length, {
      message: `a reset link for ${email}`,
      timeout: 30_000,
    })
    .toBeGreaterThan(0);
  return (await resetLinks())[0].href;
}
