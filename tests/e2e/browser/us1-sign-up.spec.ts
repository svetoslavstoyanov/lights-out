import { join } from "node:path";
import { type Locator, type Page } from "@playwright/test";
import { expect, test } from "../support/connection.ts";
import { repositoryRoot } from "../support/commands.ts";
import { containers, docker, instanceSetting, readSetting } from "../support/instance.ts";
import { type Email, emailsTo, linkTo, newEmail, waitForEmails } from "../support/mail.ts";
import { offlineUrl, productName, shown, supportEmail } from "../support/status.ts";

// User story 1 of specs/002-accounts, as a visitor meets it, with the texts of "Pages of user
// story 1" in plan.md. The API tests cover the rules; these cover what only a browser shows.

// Some tests sign up twice and wait for both emails.
test.describe.configure({ timeout: 60_000 });

const text = {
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

const pageTitle = (title: string) => `${title} - ${productName()}`;
const errorTitle = (title: string) => `Error: ${title} - ${productName()}`;

function productDomain(): string {
  const domain =
    process.env.PRODUCT_DOMAIN ?? readSetting(join(repositoryRoot, ".env"), "PRODUCT_DOMAIN");
  if (!domain) throw new Error("PRODUCT_DOMAIN is not set");
  return domain;
}

interface Details {
  email: string;
  password: string;
  displayName: string;
}

const randomHex = () => crypto.randomUUID().replaceAll("-", "");
const newPassword = () => `pw-${crypto.randomUUID()}`;
const newName = () => `P${randomHex().slice(0, 15)}`;
const newDetails = (email = newEmail()): Details => ({
  email,
  password: newPassword(),
  displayName: newName(),
});

// ---------------------------------------------------------------------------------------------
// What a visitor finds

const main = (page: Page) => page.getByRole("main");
const heading = (page: Page) => page.getByRole("heading", { level: 1 });
const link = (page: Page, name: string) => main(page).getByRole("link", { name, exact: true });
const button = (page: Page, name: string) => main(page).getByRole("button", { name, exact: true });
const emailField = (page: Page) => main(page).getByLabel(text.email, { exact: true });
const passwordField = (page: Page) => main(page).getByLabel(text.password, { exact: true });
const nameField = (page: Page) => main(page).getByLabel(text.displayName, { exact: true });
const ageBox = (page: Page) => main(page).getByRole("checkbox", { name: text.age });
const acceptBox = (page: Page) => main(page).getByRole("checkbox", { name: text.accept });

/** Where a link leads, whether it is written as a relative or an absolute address. */
const expectLeadsTo = (target: Locator, path: string) =>
  expect
    .poll(() => target.evaluate((one) => (one as HTMLAnchorElement).pathname), {
      message: `the page that the link leads to`,
    })
    .toBe(path);

/**
 * Opens a page and waits until it can be used. A page that does not exist fails here at once,
 * and not at the first field that is missing.
 */
async function open(page: Page, path: string, title: string) {
  const response = (await page.goto(path, { waitUntil: "networkidle" }))!;
  expect(response.status(), `status of ${new URL(response.url()).pathname}`).toBe(200);
  await expect(heading(page)).toHaveText(title);
  return response;
}

/** The hint and the errors that belong to a field, and nothing else. */
async function expectDescribed(field: Locator, ...parts: string[]): Promise<void> {
  if (parts.length === 0) return expect(field).toHaveAccessibleDescription("");
  const escaped = parts.map((part) => part.replaceAll(/[.*+?^${}()|[\]\\]/g, "\\$&"));
  for (const part of escaped) await expect(field).toHaveAccessibleDescription(new RegExp(part));
  await expect(field).toHaveAccessibleDescription(
    new RegExp(`^\\s*(?:(?:${escaped.join("|")})\\s*){${parts.length}}$`),
  );
}

/** Every request that sends a form, from now on. */
function sentForms(page: Page): string[] {
  const sent: string[] = [];
  page.on("request", (request) => {
    if (request.method() === "POST") sent.push(new URL(request.url()).pathname);
  });
  return sent;
}

async function fillSignUp(page: Page, details: Details): Promise<void> {
  await emailField(page).fill(details.email);
  await passwordField(page).fill(details.password);
  await nameField(page).fill(details.displayName);
  await ageBox(page).check();
  await acceptBox(page).check();
}

async function signUp(page: Page, details: Details): Promise<void> {
  await open(page, "/sign-up", text.signUpTitle);
  await fillSignUp(page, details);
  await button(page, text.signUp).click();
  await expect(heading(page)).toHaveText(text.checkEmailTitle);
}

/** Signs up and returns the confirmation link of the email that follows. */
async function signUpForLink(page: Page, details: Details, count = 1): Promise<string> {
  await signUp(page, details);
  const [email] = await waitForEmails(details.email, count);
  return linkTo(email, "/confirm-email");
}

async function confirmWith(page: Page, password: string): Promise<void> {
  await passwordField(page).fill(password);
  await button(page, text.confirm).click();
}

async function expectConfirmed(page: Page): Promise<void> {
  await expect(page).toHaveURL(/\/log-in\?done=confirmed$/);
  await expect(heading(page)).toHaveText(text.logInTitle);
  await expect(shown(page, text.confirmed)).toBeVisible();
  await expect(page).toHaveTitle(pageTitle(text.logInTitle));
}

/** A wrong password leaves the visitor on the form, with one message and an empty field. */
async function expectWrongPassword(page: Page): Promise<void> {
  await expect(shown(page, text.wrongPassword)).toBeVisible();
  await expect(heading(page)).toHaveText(text.confirmTitle);
  await expect(page).toHaveTitle(errorTitle(text.confirmTitle));
  await expect(passwordField(page)).toHaveValue("");
}

async function expectFailedLink(page: Page, reason: string, links: [string, string][]) {
  await expect(heading(page)).toHaveText(text.failedTitle);
  await expect(shown(page, reason)).toBeVisible();
  // A link that does not work is not a failed try.
  await expect(page).toHaveTitle(pageTitle(text.failedTitle));
  await expect(main(page).locator("input[type=password]")).toHaveCount(0);
  await expect(main(page).getByRole("link")).toHaveText(links.map(([name]) => name));
  for (const [name, path] of links) await expectLeadsTo(link(page, name), path);
}

const askNewLink: [string, string] = [text.askNew, "/confirm-email/new"];
const unknownLinks: [string, string][] = [askNewLink, [text.signUpAgain, "/sign-up"]];
const usedLinks: [string, string][] = [[text.logIn, "/log-in"], askNewLink];

// ---------------------------------------------------------------------------------------------
// The emails

const plain = (email: Email) => email.text.replaceAll("\r\n", "\n").trim();

/** From the product, with its name, domain and support address at the end (FR-018). */
function expectEmail(email: Email, subject: string, body: string): void {
  expect(email.subject).toBe(subject);
  expect(email.from).toEqual({ name: productName(), address: supportEmail() });
  const footer = `${productName()}\n${productDomain()}\nQuestions or problems? ${supportEmail()}`;
  const content = plain(email);
  expect(content.slice(0, body.length)).toBe(body);
  expect(content.slice(body.length).trim()).toBe(footer);
}

const confirmationText = (displayName: string, confirmLink: string) =>
  [
    `Someone signed up for ${productName()} with this email address and the display name ${displayName}.`,
    "If this was you, open this link and enter the password that you chose:",
    confirmLink,
    "The link works for 24 hours. If you got several of these emails, only the link in the newest one works.",
    "If this was not you, please ignore this email. An account that is not confirmed cannot be used, and we delete it after 7 days.",
  ].join("\n\n");

const accountExistsText = (logInLink: string, resetLink: string) =>
  [
    `Someone tried to sign up for ${productName()} with this email address. You already have an account with it, and we did not change your account.`,
    "If this was you, log in here:",
    logInLink,
    "If you forgot your password, set a new one here:",
    resetLink,
    "If this was not you, you do not need to do anything. The other person has no access to your account, and we did not tell them that it exists.",
  ].join("\n\n");

// ---------------------------------------------------------------------------------------------
// The test database

/**
 * Moves the end of a player's links into the past. The browser tests run the real app, whose clock
 * cannot be moved, so only the data of this checkout's browser tests is made older. The rule
 * itself, 24 hours, is in the API tests.
 */
function expireLinks(email: string): void {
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

// ---------------------------------------------------------------------------------------------
// The scenarios, each with and without JavaScript

for (const javaScript of [true, false]) {
  test.describe(javaScript ? "with JavaScript" : "without JavaScript", () => {
    test.use({ javaScriptEnabled: javaScript });

    test("US1-AS1 the sign-up page has its texts and fields", async ({ page }) => {
      const response = await open(page, "/sign-up", text.signUpTitle);
      expect(response.headers()["cache-control"]).toContain("no-store");
      await expect(page).toHaveTitle(pageTitle(text.signUpTitle));
      await expect(shown(page, text.allRequired)).toBeVisible();

      await expectDescribed(emailField(page), text.emailHint);
      await expectDescribed(passwordField(page), text.passwordHint);
      await expectDescribed(nameField(page), text.displayNameHint);
      await expectDescribed(ageBox(page));
      await expectDescribed(acceptBox(page), text.linksNewTab);
      await expect(ageBox(page)).not.toBeChecked();
      await expect(acceptBox(page)).not.toBeChecked();
      await expect(emailField(page)).toHaveAttribute("autocomplete", "email");
      await expect(passwordField(page)).toHaveAttribute("type", "password");
      await expect(passwordField(page)).toHaveAttribute("autocomplete", "new-password");
      await expect(nameField(page)).toHaveAttribute("autocomplete", "nickname");

      await expect(button(page, text.signUp)).toBeVisible();
      await expect(main(page)).toContainText(text.haveAccount);
      await expectLeadsTo(link(page, text.logIn), "/log-in");
    });

    test("US1-AS1 valid details lead to 'Check your email', and a confirmation email is sent", async ({
      page,
      baseURL,
    }) => {
      const details = newDetails();
      await signUp(page, details);

      await expect(page).toHaveURL(/\/sign-up\/sent$/);
      await expect(page).toHaveTitle(pageTitle(text.checkEmailTitle));
      await expect(shown(page, text.sentText)).toBeVisible();
      await expect(shown(page, text.sentPassword)).toBeVisible();
      await expect(
        main(page).getByRole("heading", { level: 2, name: text.noEmailTitle }),
      ).toBeVisible();
      const items = main(page).getByRole("listitem");
      await expect(items).toHaveCount(4);
      await expect(items.nth(0)).toContainText(text.noEmailSpam);
      await expect(items.nth(1)).toContainText(text.noEmailWrongAddress);
      await expectLeadsTo(items.nth(1).getByRole("link", { name: text.signUpAgain }), "/sign-up");
      await expect(items.nth(2)).toContainText(text.noEmailAskNew);
      await expectLeadsTo(
        items.nth(2).getByRole("link", { name: text.askNew }),
        "/confirm-email/new",
      );
      await expect(items.nth(3)).toContainText(text.noEmailLimit);
      await expect(page.locator("body")).not.toContainText(details.email);

      const [email] = await waitForEmails(details.email);
      const confirmLink = linkTo(email, "/confirm-email");
      expect(new URL(confirmLink).origin).toBe(new URL(baseURL!).origin);
      expectEmail(email, text.confirmTitle, confirmationText(details.displayName, confirmLink));
    });

    test("US1-AS1 reloading and going back send nothing twice and show no password", async ({
      page,
    }) => {
      const sent = sentForms(page);
      const details = newDetails();
      await signUp(page, details);
      await waitForEmails(details.email);

      await page.reload({ waitUntil: "networkidle" });
      await expect(heading(page)).toHaveText(text.checkEmailTitle);
      await page.goBack({ waitUntil: "networkidle" });
      await expect(heading(page)).toHaveText(text.signUpTitle);
      await expect(passwordField(page)).toHaveValue("");
      expect(sent, "forms that were sent").toHaveLength(1);
      expect(await emailsTo(details.email), "emails to the address").toHaveLength(1);
    });

    test("US1-AS2 the link and the password confirm the account, and lead to log in", async ({
      page,
    }) => {
      const details = newDetails();
      const confirmLink = await signUpForLink(page, details);

      const response = await open(page, confirmLink, text.confirmTitle);
      expect(response.headers()["cache-control"]).toContain("no-store");
      await expect(page).toHaveTitle(pageTitle(text.confirmTitle));
      await expect(shown(page, text.confirmText)).toBeVisible();
      await expect(shown(page, text.allRequired)).toHaveCount(0);
      await expectDescribed(passwordField(page));
      await expect(passwordField(page)).toHaveAttribute("type", "password");
      await expect(passwordField(page)).toHaveAttribute("autocomplete", "current-password");

      // An email program that opens the link changes nothing.
      await open(page, confirmLink, text.confirmTitle);

      const sent = sentForms(page);
      await confirmWith(page, details.password);
      await expectConfirmed(page);

      await page.reload({ waitUntil: "networkidle" });
      await expectConfirmed(page);
      expect(sent, "forms that were sent").toHaveLength(1);

      // Back to where the password was typed. The link is used by now.
      await page.goBack({ waitUntil: "networkidle" });
      await expect(heading(page)).not.toHaveText(text.logInTitle);
      for (const field of await main(page).locator("input[type=password]").all()) {
        await expect(field).toHaveValue("");
      }
      expect(sent, "forms that were sent").toHaveLength(1);
    });

    test("US1-AS2 the log-in page says nothing about confirming when the visitor just opens it", async ({
      page,
    }) => {
      const response = await open(page, "/log-in", text.logInTitle);
      expect(response.headers()["cache-control"]).toContain("no-store");
      await expect(page).toHaveTitle(pageTitle(text.logInTitle));
      await expect(shown(page, text.confirmed)).toHaveCount(0);
    });

    test("US1-AS3 an address with a confirmed account gets the same page, and its owner an email", async ({
      page,
      baseURL,
    }) => {
      const owner = newDetails();
      await page.goto(await signUpForLink(page, owner));
      await confirmWith(page, owner.password);
      await expectConfirmed(page);

      await signUp(page, newDetails());
      const forNewAddress = await main(page).innerText();

      await signUp(page, newDetails(owner.email));
      await expect(page).toHaveURL(/\/sign-up\/sent$/);
      expect(await main(page).innerText()).toBe(forNewAddress);

      const [email] = await waitForEmails(owner.email, 2);
      const logInLink = linkTo(email, "/log-in");
      const resetLink = linkTo(email, "/forgot-password");
      expect(new URL(logInLink).origin).toBe(new URL(baseURL!).origin);
      expect(new URL(resetLink).origin).toBe(new URL(baseURL!).origin);
      expectEmail(email, "You already have an account", accountExistsText(logInLink, resetLink));
      // The page of the other link comes with user story 3.
      await open(page, logInLink, text.logInTitle);
    });

    test("US1-AS4 a used link says so and offers to log in or to get a new one", async ({
      page,
    }) => {
      const details = newDetails();
      const confirmLink = await signUpForLink(page, details);
      await page.goto(confirmLink);
      await confirmWith(page, details.password);
      await expectConfirmed(page);

      const response = (await page.goto(confirmLink))!;
      expect(response.headers()["cache-control"]).toContain("no-store");
      await expectFailedLink(page, text.used, usedLinks);
    });

    test("US1-AS4 a link that is used while its page is open says so after sending", async ({
      page,
      context,
    }) => {
      const details = newDetails();
      const confirmLink = await signUpForLink(page, details);
      await open(page, confirmLink, text.confirmTitle);

      const other = await context.newPage();
      await open(other, confirmLink, text.confirmTitle);
      await confirmWith(other, details.password);
      await expectConfirmed(other);

      await confirmWith(page, details.password);
      await expectFailedLink(page, text.used, usedLinks);
    });

    test("US1-AS4 an expired link says so, and a new one can be asked for", async ({ page }) => {
      const details = newDetails();
      const confirmLink = await signUpForLink(page, details);
      expireLinks(details.email);

      await page.goto(confirmLink);
      await expectFailedLink(page, text.expired, [askNewLink]);

      await link(page, text.askNew).click();
      await expect(heading(page)).toHaveText(text.newLinkTitle);
    });

    test("US1-AS4 an incomplete, missing or too long link offers a new one or a new sign-up", async ({
      page,
    }) => {
      for (const path of [
        "/confirm-email?token=not-a-link-of-ours",
        "/confirm-email",
        `/confirm-email?token=${"a".repeat(2000)}`,
      ]) {
        const response = (await page.goto(path))!;
        expect(response.status()).toBe(200);
        expect(response.headers()["cache-control"]).toContain("no-store");
        await expectFailedLink(page, text.unknown, unknownLinks);
      }
    });

    test("US1-AS4 asking for a new link sends one, and the older link says that it was replaced", async ({
      page,
    }) => {
      const details = newDetails();
      const oldLink = await signUpForLink(page, details);

      const response = await open(page, "/confirm-email/new", text.newLinkTitle);
      expect(response.headers()["cache-control"]).toContain("no-store");
      await expect(page).toHaveTitle(pageTitle(text.newLinkTitle));
      await expect(shown(page, text.newLinkText)).toBeVisible();
      await expect(shown(page, text.allRequired)).toHaveCount(0);
      await expectDescribed(emailField(page));
      await expect(emailField(page)).toHaveAttribute("autocomplete", "email");

      await emailField(page).fill(details.email);
      await button(page, text.sendNewLink).click();

      await expect(shown(page, text.newLinkSent)).toBeVisible();
      await expect(page).toHaveTitle(pageTitle(text.checkEmailTitle));
      await expect(heading(page)).toHaveText(text.newLinkTitle);
      await expect(emailField(page)).toHaveValue(details.email);
      await expect(
        main(page).getByRole("heading", { level: 2, name: text.noEmailTitle }),
      ).toBeVisible();
      const items = main(page).getByRole("listitem");
      await expect(items).toHaveCount(4);
      await expect(items.nth(0)).toContainText(text.noEmailSpam);
      await expect(items.nth(1)).toContainText(text.noEmailLimit);
      await expect(items.nth(2)).toContainText(text.noEmailConfirmed);
      await expectLeadsTo(items.nth(2).getByRole("link", { name: text.logIn }), "/log-in");
      await expect(items.nth(3)).toContainText(text.noEmailWeek);
      await expectLeadsTo(items.nth(3).getByRole("link", { name: text.signUpAgain }), "/sign-up");

      const [email] = await waitForEmails(details.email, 2);
      const newLink = linkTo(email, "/confirm-email");
      expect(newLink).not.toBe(oldLink);
      // The older link stops working once the newer email has been handed over.
      await expect(async () => {
        await page.goto(oldLink);
        await expect(heading(page)).toHaveText(text.failedTitle, { timeout: 1000 });
      }).toPass({ timeout: 10_000 });
      await expectFailedLink(page, text.replaced, [askNewLink]);

      await open(page, newLink, text.confirmTitle);
      await confirmWith(page, details.password);
      await expectConfirmed(page);
    });

    test("US1-AS4 asking for a new link says the same for every address", async ({ page }) => {
      const unconfirmed = newDetails();
      await signUp(page, unconfirmed);
      const confirmed = newDetails();
      await page.goto(await signUpForLink(page, confirmed));
      await confirmWith(page, confirmed.password);
      await expectConfirmed(page);

      const seen: string[] = [];
      for (const email of [newEmail(), unconfirmed.email, confirmed.email]) {
        await open(page, "/confirm-email/new", text.newLinkTitle);
        await emailField(page).fill(email);
        await button(page, text.sendNewLink).click();
        await expect(shown(page, text.newLinkSent)).toBeVisible();
        await expect(emailField(page)).toHaveValue(email);
        seen.push(`${await page.title()}\n${await main(page).innerText()}`);
      }
      expect(seen[1], "an unconfirmed address").toBe(seen[0]);
      expect(seen[2], "a confirmed address").toBe(seen[0]);
    });

    test("US1-AS5 a wrong address for a new link is shown at its field and stays", async ({
      page,
    }) => {
      await open(page, "/confirm-email/new", text.newLinkTitle);
      const sent = sentForms(page);
      await emailField(page).fill("name.example");
      await button(page, text.sendNewLink).click();

      await expectDescribed(emailField(page), text.invalidEmail);
      await expect(emailField(page)).toHaveValue("name.example");
      await expect(shown(page, text.newLinkSent)).toHaveCount(0);
      // With JavaScript, the browser finds it and sends nothing.
      expect(sent).toHaveLength(javaScript ? 0 : 1);
    });

    test("US1-AS5 wrong details are shown at their fields, and what was typed stays", async ({
      page,
    }) => {
      await open(page, "/sign-up", text.signUpTitle);
      const sent = sentForms(page);
      await emailField(page).fill("name.example");
      await passwordField(page).fill("short-é");
      await nameField(page).fill("ab");
      await button(page, text.signUp).click();

      await expectDescribed(emailField(page), text.emailHint, text.invalidEmail);
      await expectDescribed(
        passwordField(page),
        text.passwordHint,
        text.passwordTooShort,
        text.passwordCharacters,
      );
      await expectDescribed(nameField(page), text.displayNameHint, text.nameTooShort);
      await expectDescribed(ageBox(page), text.mustAccept);
      await expectDescribed(acceptBox(page), text.linksNewTab, text.termsRequired);
      await expect(shown(page, text.termsRequired)).toBeVisible();
      await expect(heading(page)).toHaveText(text.signUpTitle);
      await expect(emailField(page)).toHaveValue("name.example");
      await expect(nameField(page)).toHaveValue("ab");
      if (javaScript) {
        // The browser finds these problems, sends nothing and keeps the password.
        expect(sent).toEqual([]);
        await expect(passwordField(page)).toHaveValue("short-é");
      } else {
        // The server found them, and never sends a password back.
        await expect(shown(page, text.validationFailed)).toBeVisible();
        await expect(page).toHaveTitle(errorTitle(text.signUpTitle));
        await expect(passwordField(page)).toHaveValue("");
        expect(await page.content()).not.toContain("short-é");
      }
    });

    test("US1-AS5 an empty form asks for every field", async ({ page }) => {
      await open(page, "/sign-up", text.signUpTitle);
      await button(page, text.signUp).click();

      await expectDescribed(emailField(page), text.emailHint, text.required);
      await expectDescribed(passwordField(page), text.passwordHint, text.required);
      await expectDescribed(nameField(page), text.displayNameHint, text.required);
      await expectDescribed(ageBox(page), text.mustAccept);
      await expectDescribed(acceptBox(page), text.linksNewTab, text.termsRequired);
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

      await expectDescribed(nameField(page), text.displayNameHint, text.nameTaken);
      await expectDescribed(passwordField(page), text.passwordHint, text.passwordAgain);
      await expectDescribed(emailField(page), text.emailHint);
      await expect(shown(page, text.validationFailed)).toBeVisible();
      await expect(page).toHaveTitle(errorTitle(text.signUpTitle));
      await expect(emailField(page)).toHaveValue(second.email);
      await expect(nameField(page)).toHaveValue(second.displayName);
      await expect(ageBox(page)).toBeChecked();
      await expect(acceptBox(page)).toBeChecked();
      await expect(passwordField(page)).toHaveValue("");
      expect(await page.content()).not.toContain(second.password);

      const otherName = newName();
      await nameField(page).fill(otherName);
      // With JavaScript, what only the server can know goes away when the field changes.
      if (javaScript) await expect(shown(page, text.nameTaken)).toHaveCount(0);
      await passwordField(page).fill(second.password);
      await button(page, text.signUp).click();
      await expect(heading(page)).toHaveText(text.checkEmailTitle);
      const [email] = await waitForEmails(second.email);
      expect(plain(email)).toContain(`the display name ${otherName}.`);
    });

    test("US1-AS5 a password that is too common is shown at the password", async ({ page }) => {
      // On the list of common passwords, and long enough for every other rule.
      const details = { ...newDetails(), password: "1q2w3e4r5t6y" };
      await open(page, "/sign-up", text.signUpTitle);
      await fillSignUp(page, details);
      await button(page, text.signUp).click();

      await expectDescribed(passwordField(page), text.passwordHint, text.tooCommon);
      await expect(page).toHaveTitle(errorTitle(text.signUpTitle));
      await expect(passwordField(page)).toHaveValue("");
      await expect(emailField(page)).toHaveValue(details.email);
      await expect(nameField(page)).toHaveValue(details.displayName);
    });

    test("US1-AS5 terms that changed meanwhile must be accepted again", async ({ page }) => {
      const details = newDetails();
      await open(page, "/sign-up", text.signUpTitle);
      await fillSignUp(page, details);
      // The form as a visitor sends it whose page is older than the current terms.
      await page.route("**/sign-up**", async (route) => {
        const request = route.request();
        if (request.method() !== "POST") return route.fallback();
        const body = request.postData()!;
        expect(body, "the versions that the visitor saw are sent").toMatch(/\d{4}-\d{2}-\d{2}/);
        await route.continue({ postData: body.replaceAll(/\d{4}-\d{2}-\d{2}/g, "2000-01-01") });
      });
      await button(page, text.signUp).click();

      await expectDescribed(acceptBox(page), text.linksNewTab, text.outdated);
      await expect(page).toHaveTitle(errorTitle(text.signUpTitle));
      await expect(acceptBox(page)).not.toBeChecked();
      await expect(ageBox(page)).toBeChecked();
      await expect(emailField(page)).toHaveValue(details.email);
      await expect(nameField(page)).toHaveValue(details.displayName);
      await expect(passwordField(page)).toHaveValue("");
      await expectDescribed(passwordField(page), text.passwordHint, text.passwordAgain);

      // The form came back with the current versions.
      await page.unrouteAll({ behavior: "wait" });
      await passwordField(page).fill(details.password);
      await acceptBox(page).check();
      await button(page, text.signUp).click();
      await expect(heading(page)).toHaveText(text.checkEmailTitle);
    });

    test("US1-AS5 when the service cannot be reached, what was typed stays", async ({ page }) => {
      const details = newDetails();
      await open(page, `${offlineUrl()}/sign-up`, text.signUpTitle);
      await fillSignUp(page, details);
      await button(page, text.signUp).click();

      await expect(shown(page, text.unreachable)).toBeVisible();
      await expect(page).toHaveTitle(errorTitle(text.signUpTitle));
      await expect(emailField(page)).toHaveValue(details.email);
      await expect(nameField(page)).toHaveValue(details.displayName);
      await expect(ageBox(page)).toBeChecked();
      await expect(acceptBox(page)).toBeChecked();
      await expect(passwordField(page)).toHaveValue("");
      await expectDescribed(passwordField(page), text.passwordHint, text.passwordAgain);
    });

    test("US1-AS6 signing up again replaces the details and the link", async ({ page }) => {
      const first = newDetails();
      const oldLink = await signUpForLink(page, first);
      const forFirst = await main(page).innerText();

      const second = newDetails(first.email);
      await signUp(page, second);
      expect(await main(page).innerText()).toBe(forFirst);

      const [email] = await waitForEmails(first.email, 2);
      const newLink = linkTo(email, "/confirm-email");
      expectEmail(email, text.confirmTitle, confirmationText(second.displayName, newLink));

      await page.goto(oldLink);
      await expectFailedLink(page, text.replaced, [askNewLink]);

      await open(page, newLink, text.confirmTitle);
      await confirmWith(page, first.password);
      await expectWrongPassword(page);
      await confirmWith(page, second.password);
      await expectConfirmed(page);
    });

    test("US1-AS6 signing up again with the same details works", async ({ page }) => {
      const details = newDetails();
      await signUp(page, details);
      await signUp(page, details);
      await waitForEmails(details.email, 2);
    });

    test("US1-AS7 a wrong password explains what to do, and the link still works", async ({
      page,
    }) => {
      const details = newDetails();
      const confirmLink = await signUpForLink(page, details);
      await open(page, confirmLink, text.confirmTitle);
      await confirmWith(page, "not-the-password");

      await expectWrongPassword(page);
      await expectLeadsTo(link(page, text.signUpAgain), "/sign-up");
      expect(await page.content()).not.toContain("not-the-password");

      await confirmWith(page, details.password);
      await expectConfirmed(page);
    });

    test("US1-AS7 after 5 wrong passwords the right one is refused too", async ({ page }) => {
      const details = newDetails();
      const confirmLink = await signUpForLink(page, details);
      await open(page, confirmLink, text.confirmTitle);
      for (let attempt = 1; attempt <= 5; attempt++) {
        const answered = page.waitForResponse((one) => one.request().method() === "POST");
        await confirmWith(page, `wrong-password-${attempt}`);
        await answered;
        await expectWrongPassword(page);
      }

      await confirmWith(page, details.password);
      await expect(shown(page, text.locked)).toBeVisible();
      await expect(page).toHaveTitle(errorTitle(text.confirmTitle));
      await expect(passwordField(page)).toHaveValue("");
      await expectLeadsTo(link(page, text.signUpAgain), "/sign-up");

      // The link itself is as before: still not used.
      await open(page, confirmLink, text.confirmTitle);
    });

    test("FR-016 the terms and privacy policy can be read without an account", async ({ page }) => {
      for (const [path, title, footerLink] of [
        ["/terms", text.termsTitle, "Terms of use"],
        ["/privacy", text.privacyTitle, "Privacy policy"],
      ]) {
        await page.goto("/");
        const inFooter = page.getByRole("contentinfo").getByRole("link", { name: footerLink });
        await inFooter.click({ timeout: 5000 });
        await expect(page).toHaveURL(new RegExp(`${path}$`));

        await open(page, path, title);
        await expect(page).toHaveTitle(pageTitle(title));
        await expect(shown(page, text.draft)).toBeVisible();
        await expect(main(page).getByText(/^Version \d{4}-\d{2}-\d{2}$/)).toBeVisible();
        await expect(main(page).getByRole("heading", { level: 2 }).first()).toBeVisible();
      }
      // What the privacy policy has to say (plan.md, T030).
      await expect(main(page)).toContainText("IP address");
      await expect(main(page)).toContainText("90 days");
      await expect(main(page)).toContainText(supportEmail());
    });

    test("FR-016 the links of the sign-up form open a new tab, and what was typed stays", async ({
      page,
      context,
    }) => {
      await open(page, "/sign-up", text.signUpTitle);
      const details = newDetails();
      await fillSignUp(page, details);
      await acceptBox(page).uncheck();

      for (const [name, path, title] of [
        ["terms of use", "/terms", text.termsTitle],
        ["privacy policy", "/privacy", text.privacyTitle],
      ]) {
        await expectLeadsTo(link(page, name), path);
        const [tab] = await Promise.all([context.waitForEvent("page"), link(page, name).click()]);
        await expect(heading(tab)).toHaveText(title);
        await tab.close();
      }
      await expect(emailField(page)).toHaveValue(details.email);
      await expect(passwordField(page)).toHaveValue(details.password);
      await expect(nameField(page)).toHaveValue(details.displayName);
      await expect(acceptBox(page)).not.toBeChecked();
    });
  });
}

test("US1-AS4 a link that fails while the service cannot be reached shows the error page", async ({
  page,
}) => {
  await page.goto(`${offlineUrl()}/confirm-email?token=abc`);
  await expect(heading(page)).toHaveText("No connection");
});
