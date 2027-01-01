import { type Browser, type Page } from "@playwright/test";
import {
  askForResetLink,
  button,
  createAccount,
  emailField,
  fillSignUp,
  heading,
  inOwnBrowser,
  logInToAccount,
  main,
  newDetails,
  newPassword,
  open,
  passwordField,
  signUp,
  signUpForLink,
  text,
} from "../support/accounts.ts";
import { expect, test } from "../support/connection.ts";
import { emailsTo, waitForEmails } from "../support/mail.ts";
import { formOf, sendFromOtherWebsite } from "../support/other-website.ts";

// The forms that need no session, sent from another website (specs/002-accounts research.md 11).
// The web server refuses them. The forms of a logged-in player are with their user stories.

interface Filled {
  /** What a player can see right after the refused form. */
  nothingHappened: () => Promise<void>;
  /** What a player can see after the same form was sent from this website. */
  happened: () => Promise<void>;
}

/**
 * Emails leave one at a time and in order. So when the email of a later sign-up is here, every email
 * that was asked for before it has arrived, and the count for this address is final.
 */
async function expectEmails(browser: Browser, address: string, count: number) {
  await waitForEmails(address, count);
  const later = newDetails();
  await inOwnBrowser(browser, (other) => signUp(other, later));
  await waitForEmails(later.email);
  expect(await emailsTo(address), `emails to ${address}`).toHaveLength(count);
}

const forms: [name: string, fill: (page: Page, browser: Browser) => Promise<Filled>][] = [
  [
    "a sign-up",
    async (page, browser) => {
      const details = newDetails();
      await open(page, "/sign-up", text.signUpTitle);
      await fillSignUp(page, details);
      return {
        nothingHappened: () => expectEmails(browser, details.email, 0),
        happened: () => expectEmails(browser, details.email, 1),
      };
    },
  ],
  [
    "a confirmation",
    async (page, browser) => {
      const details = newDetails();
      const confirmLink = await signUpForLink(page, details);
      await open(page, confirmLink, text.confirmTitle);
      await passwordField(page).fill(details.password);
      return {
        // The link is not used up: it still shows the form.
        nothingHappened: async () => {
          await open(page, confirmLink, text.confirmTitle);
        },
        happened: () => inOwnBrowser(browser, (other) => logInToAccount(other, details)),
      };
    },
  ],
  [
    "a request for a new confirmation link",
    async (page, browser) => {
      const details = newDetails();
      await signUpForLink(page, details);
      await open(page, "/confirm-email/new", text.newLinkTitle);
      await emailField(page).fill(details.email);
      // The email of the sign-up, and then one new link.
      return {
        nothingHappened: () => expectEmails(browser, details.email, 1),
        happened: () => expectEmails(browser, details.email, 2),
      };
    },
  ],
  [
    "a request for a password reset",
    async (page, browser) => {
      const account = await createAccount(browser);
      await open(page, "/forgot-password", "Reset your password");
      await emailField(page).fill(account.email);
      // The email of the sign-up, and then one reset link.
      return {
        nothingHappened: () => expectEmails(browser, account.email, 1),
        happened: () => expectEmails(browser, account.email, 2),
      };
    },
  ],
  [
    "a password reset",
    async (page, browser) => {
      const account = await createAccount(browser);
      const resetLink = await askForResetLink(browser, account.email);
      const password = newPassword();
      await open(page, resetLink, "Set a new password");
      await main(page).getByLabel("New password", { exact: true }).fill(password);
      const logInWith = (one: string) =>
        inOwnBrowser(browser, (other) => logInToAccount(other, { ...account, password: one }));
      return {
        nothingHappened: async () => {
          await logInWith(account.password);
          await open(page, resetLink, "Set a new password");
          await expect(button(page, "Save new password")).toBeVisible();
          await expect(heading(page)).toHaveText("Set a new password");
        },
        happened: () => logInWith(password),
      };
    },
  ],
];

for (const [name, fill] of forms) {
  test(`${name} sent from another website is refused and changes nothing`, async ({
    page,
    browser,
  }) => {
    const { nothingHappened, happened } = await fill(page, browser);
    const form = await formOf(page);
    const typed = form.fields.map(([, one]) => one);
    expect(
      typed.some((one) => one !== ""),
      "the form is filled in",
    ).toBe(true);

    expect(await sendFromOtherWebsite(page, form), "from a form of another website").toBe(403);
    await nothingHappened();

    // The same form from this website works, so only its origin was the reason.
    const response = await page.request.post(form.action, {
      form: Object.fromEntries(form.fields),
      headers: { origin: new URL(form.action).origin, accept: "text/html" },
      maxRedirects: 0,
    });
    expect([200, 303], "status from this website").toContain(response.status());
    await happened();
  });
}
