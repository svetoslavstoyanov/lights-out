import { join } from "node:path";
import { type Browser, type BrowserContext, type Page } from "@playwright/test";
import { repositoryRoot } from "./commands.ts";
import { connectionHeaders, expect } from "./connection.ts";
import { containers, docker, instanceSetting, readSetting } from "./instance.ts";
import { linkTo, newEmail, waitForEmails } from "./mail.ts";
import { productName, value } from "./status.ts";

// The pages of user story 1 of specs/002-accounts as a visitor finds them, with the texts of
// "Pages of user story 1" in plan.md, and logging in with those of user story 2.

export const text = {
  signUpTitle: "Sign up",
  allRequired: "All fields are required.",
  email: "Email address",
  password: "Password",
  displayName: "Display name",
  emailHint: "We will send you a link to confirm it.",
  passwordHint: "Use at least 12 characters.",
  displayNameHint: "3 to 20 characters: letters a-z, digits, - and _.",
  age: "I am at least 16 years old.",
  accept: "I accept the terms of use and the privacy policy.",
  linksNewTab: "The links open in a new tab.",
  signUp: "Sign up",
  showPassword: "Show password",
  signUpBusy: "Signing up…",
  confirmBusy: "Confirming…",
  sendNewLinkBusy: "Sending…",
  haveAccount: "Do you already have an account?",
  logIn: "Log in",
  passwordAgain: "Please enter your password again.",

  checkEmailTitle: "Check your email",
  sentText:
    "We are sending an email to the address that you entered. It tells you what to do next.",
  sentPassword:
    "To confirm your email address, you will also need the password that you just chose.",
  noEmailTitle: "No email after a few minutes?",
  noEmailSpam: "Look in your spam folder too.",
  noEmailWrongAddress:
    "Was there a mistake in the address? Then sign up again with the right one. You will need another display name.",
  noEmailAskNew: "Is the address right? Then ask for a new link.",
  noEmailLimit:
    "We send only a few emails per hour to one address. If you asked several times, please wait an hour.",
  noEmailConfirmed: "Perhaps your email address is already confirmed. Then you can log in.",
  noEmailWeek: "Did you sign up more than 7 days ago? Then please sign up again.",
  signUpAgain: "Sign up again",
  askNew: "Ask for a new link",

  confirmTitle: "Confirm your email address",
  confirmText: "Enter the password that you chose when you signed up.",
  confirm: "Confirm email address",
  wrongPassword:
    "This is not the password that you chose when you signed up. If you forgot it, sign up again with the same email address to set a new one.",
  locked:
    "Too many attempts. Please wait 15 minutes before you try again. If you forgot your password, sign up again with the same email address to set a new one. You still need to wait before you confirm it.",
  failedTitle: "This link does not work",
  used: "It has already been used, so your email address is confirmed. You can log in now.",
  replaced: "This link has been replaced. Please use the one in our newest email.",
  expired: "This link is too old. Please ask for a new one.",
  unknown:
    "Please check that the link is complete. If you signed up more than 7 days ago, please sign up again.",

  newLinkTitle: "Get a new confirmation link",
  newLinkText: "Enter the email address that you signed up with.",
  sendNewLink: "Send a new link",
  newLinkSent:
    "If this email address still needs to be confirmed, you will get an email with a new link in a few minutes. Only the newest link works.",

  logInTitle: "Log in",
  confirmed: "Your email address is confirmed. You can now log in.",

  termsTitle: "Terms of use",
  privacyTitle: "Privacy policy",
  draft: "This is a draft. It can still change.",

  validationFailed: "Some details need a change. Please check them and try again.",
  unreachable: "We cannot be reached right now. Please try again in a moment.",
  required: "Please fill this in.",
  invalidEmail: "Please enter an email address, such as name@example.com.",
  passwordTooShort: "Please use at least 12 characters.",
  passwordCharacters:
    "Please use only the letters a-z and A-Z, digits, spaces and the special characters of an English keyboard, such as !@#.",
  nameTooShort: "Please use at least 3 characters.",
  nameTaken: "This display name is already taken. Please choose another one.",
  tooCommon: "This password is too common. Please choose another one.",
  mustAccept: "Please confirm that you are at least 16 years old.",
  termsRequired: "Please accept the terms of use and the privacy policy.",
  outdated:
    "The terms of use or the privacy policy have changed. Please read them and accept them again.",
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

export const randomHex = () => crypto.randomUUID().replaceAll("-", "");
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

/** Every request that sends a form, from now on. */
export function sentForms(page: Page): string[] {
  const sent: string[] = [];
  page.on("request", (request) => {
    if (request.method() === "POST") sent.push(new URL(request.url()).pathname);
  });
  return sent;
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

/** The texts of the login and account pages, by their message keys, so that a test can translate them. */
const logInWords = {
  form_email: text.email,
  form_password: text.password,
  log_in_stay: "Stay logged in",
  log_in_submit: text.logIn,
  account_title: "Your account",
  sign_up_display_name: text.displayName,
};
export type LogInWords = typeof logInWords;

export const emailInput = (page: Page, w: LogInWords = logInWords) =>
  main(page).getByLabel(w.form_email, { exact: true });
export const passwordInput = (page: Page, w: LogInWords = logInWords) =>
  main(page).getByLabel(w.form_password, { exact: true });
export const stayBox = (page: Page, w: LogInWords = logInWords) =>
  main(page).getByRole("checkbox", { name: w.log_in_stay, exact: true });
export const logInButton = (page: Page, w: LogInWords = logInWords) =>
  button(page, w.log_in_submit);

export async function fillLogIn(
  page: Page,
  { email, password }: { email: string; password: string },
  { stay = false, w = logInWords } = {},
): Promise<void> {
  await emailInput(page, w).fill(email);
  await passwordInput(page, w).fill(password);
  if (stay) await stayBox(page, w).check();
}

/** Fills in the login form of the page that is open, and sends it. */
export async function logIn(
  page: Page,
  details: { email: string; password: string },
  options: { stay?: boolean; w?: LogInWords } = {},
): Promise<void> {
  await fillLogIn(page, details, options);
  await logInButton(page, options.w).click();
}

export async function expectAccountPage(
  page: Page,
  details: Details,
  w: LogInWords = logInWords,
): Promise<void> {
  await expect(heading(page)).toHaveText(w.account_title);
  expect(new URL(page.url()).pathname).toBe("/account");
  await expect(value(main(page), w.sign_up_display_name)).toHaveText(details.displayName);
  await expect(value(main(page), w.form_email)).toHaveText(details.email);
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

/**
 * Moves the end of a player's links into the past. The browser tests run the real app, whose clock
 * cannot be moved, so only the data of this checkout's browser tests is made older. The rule
 * itself, 24 hours, is in the API tests.
 */
export function expireLinks(email: string): void {
  const instance = instanceSetting(repositoryRoot, "INSTANCE_NAME");
  const found = containers(`${instance}-test`).find((one) => one.image.includes("postgres"));
  if (!found) throw new Error(`No running PostgreSQL in the Compose project ${instance}-test`);
  const output = docker(
    "exec",
    found.id,
    "psql",
    `--username=${readSetting(join(repositoryRoot, ".env"), "POSTGRES_USER")}`,
    `--dbname=${instanceSetting(repositoryRoot, "POSTGRES_DB")}`,
    "--set=ON_ERROR_STOP=1",
    "--no-align",
    "--tuples-only",
    `--command=UPDATE "EmailLinks" SET "ExpiresAt" = now() - interval '1 minute' WHERE "AccountId" IN (SELECT "Id" FROM "Accounts" WHERE lower("Email") = lower('${email}')) RETURNING 'expired'`,
  );
  expect(output, "the link that was made older").toContain("expired");
}
