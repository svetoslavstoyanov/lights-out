import { type Page } from "@playwright/test";
import {
  acceptBox,
  ageBox,
  askForResetLink,
  button,
  createAccount,
  emailField,
  link,
  logInToAccount,
  main,
  nameField,
  newDetails,
  passwordField,
  signUpForLink,
  stayBox,
  text,
} from "../support/accounts.ts";
import { checkPage, type PageCheck } from "../support/checks.ts";
import { test } from "../support/connection.ts";

// One check of each page: axe finds nothing in light and dark mode, it fits 320 pixels also with
// 200% text, a form with errors passes the same, the keyboard reaches its controls in order with a
// visible focus, and every text is in the test language. The status page is in
// us2-accessibility.spec.ts.

const unknownPath = "/this-page-does-not-exist";

/** An address too long for one line. */
const longAccount = () =>
  newDetails(`a-very-long-name-of-a-player-${crypto.randomUUID()}@a-long-domain-name.test.example`);

test("SC-005 the start page", async ({ page }) => {
  await checkPage(page, "/", { controls: [] });
});

test("SC-005 the page of an unknown address", async ({ page }) => {
  await checkPage(page, unknownPath, {
    status: 404,
    controls: [["link to the start page", link(page, "Go to the start page")]],
  });
});

test("SC-005 the sign-up page", async ({ page }) => {
  await checkPage(page, "/sign-up", {
    notStored: true,
    submit: button(page, text.signUp),
    controls: [
      ["email address", emailField(page)],
      ["password", passwordField(page)],
      ["show password button", button(page, text.showPassword)],
      ["display name", nameField(page)],
      ["age checkbox", ageBox(page)],
      ["terms checkbox", acceptBox(page)],
      ["terms link", link(page, "terms of use")],
      ["privacy link", link(page, "privacy policy")],
      ["sign-up button", button(page, text.signUp)],
      ["log-in link", link(page, text.logIn)],
    ],
  });
});

test("SC-005 the page after signing up", async ({ page }) => {
  await checkPage(page, "/sign-up/sent", {
    controls: [
      ["link to sign up again", link(page, text.signUpAgain)],
      ["link to ask for a new link", link(page, text.askNew)],
    ],
  });
});

test("SC-005 the confirmation page, with a link that works and one that does not", async ({
  page,
}) => {
  const confirmLink = await signUpForLink(page, newDetails());
  await checkPage(page, confirmLink, {
    notStored: true,
    submit: button(page, text.confirm),
    controls: [
      ["password", passwordField(page)],
      ["show password button", button(page, text.showPassword)],
      ["confirm button", button(page, text.confirm)],
    ],
  });
  await page.context().clearCookies();
  await checkPage(page, "/confirm-email", {
    notStored: true,
    controls: [
      ["link to ask for a new link", link(page, text.askNew)],
      ["link to sign up again", link(page, text.signUpAgain)],
    ],
  });
});

test("SC-005 the page to ask for a new confirmation link", async ({ page }) => {
  await checkPage(page, "/confirm-email/new", {
    notStored: true,
    submit: button(page, text.sendNewLink),
    controls: [
      ["email address", emailField(page)],
      ["send button", button(page, text.sendNewLink)],
    ],
  });
});

test("SC-005 the login page", async ({ page }) => {
  await checkPage(page, "/log-in", {
    notStored: true,
    submit: button(page, text.logIn),
    controls: [
      ["email address", emailField(page)],
      ["password", passwordField(page)],
      ["show password button", button(page, text.showPassword)],
      ["checkbox", stayBox(page)],
      ["login button", button(page, text.logIn)],
      ["reset link", link(page, "Forgot your password?")],
      ["sign-up link", link(page, "Sign up")],
    ],
  });
});

test("SC-005 the page to ask for a password reset", async ({ page }) => {
  const send = button(page, "Send reset email");
  await checkPage(page, "/forgot-password", {
    notStored: true,
    submit: send,
    controls: [
      ["email address", emailField(page)],
      ["send button", send],
    ],
  });
});

test("SC-005 the reset page, with a link that works and one that does not", async ({
  page,
  browser,
}) => {
  const account = await createAccount(browser);
  const save = button(page, "Save new password");
  await checkPage(page, await askForResetLink(browser, account.email), {
    notStored: true,
    submit: save,
    controls: [
      ["new password", main(page).getByLabel("New password", { exact: true })],
      ["show password button", button(page, text.showPassword)],
      ["save button", save],
    ],
  });
  await page.context().clearCookies();
  await checkPage(page, "/reset-password", {
    notStored: true,
    controls: [["link to ask for a new link", link(page, text.askNew)]],
  });
});

for (const path of ["/terms", "/privacy"]) {
  test(`SC-005 FR-016 ${path} can be read without an account`, async ({ page }) => {
    await checkPage(page, path);
  });
}

test("SC-004 the page after a deletion", async ({ page }) => {
  await checkPage(page, "/account-deleted", {
    controls: [["link to the start page", link(page, "Go to the start page")]],
  });
});

const accountPages: [name: string, path: string, check: (page: Page) => PageCheck][] = [
  [
    "SC-005 the account page",
    "/account",
    (page) => ({
      controls: [
        ["link to change the name", link(page, "Change display name")],
        ["link to change the password", link(page, "Change password")],
        ["logout button", button(page, "Log out")],
        ["delete link", link(page, "Delete account")],
      ],
    }),
  ],
  [
    "SC-004 the deletion page",
    "/account/delete",
    (page) => ({
      submit: button(page, "Delete my account"),
      controls: [
        ["privacy link", link(page, "Read more in the privacy policy")],
        ["password", passwordField(page)],
        ["show password button", button(page, text.showPassword)],
        ["delete button", button(page, "Delete my account")],
        ["link back", link(page, "Back to your account")],
      ],
    }),
  ],
  [
    "SC-004 the password page",
    "/account/password",
    (page) => ({
      submit: button(page, "Save new password"),
      controls: [
        ["current password", main(page).getByLabel("Current password", { exact: true })],
        ["button to show the current password", button(page, "Show current password")],
        ["new password", main(page).getByLabel("New password", { exact: true })],
        ["button to show the new password", button(page, "Show new password")],
        ["save button", button(page, "Save new password")],
        ["link back", link(page, "Back to your account")],
      ],
    }),
  ],
  [
    "SC-004 the display name page",
    "/account/display-name",
    (page) => ({
      submit: button(page, "Save new name"),
      controls: [
        ["name field", nameField(page)],
        ["save button", button(page, "Save new name")],
        ["link back", link(page, "Back to your account")],
      ],
    }),
  ],
];

for (const [name, path, check] of accountPages) {
  test(name, async ({ page, browser }) => {
    const account = await createAccount(browser, longAccount());
    await logInToAccount(page, account);
    await checkPage(page, path, {
      notStored: true,
      values: [account.email, account.displayName],
      ...check(page),
    });
  });
}
