import { type Browser, type Locator, type Page } from "@playwright/test";
import {
  button,
  createAccount,
  type Details,
  expectAccountPage,
  heading,
  link,
  logIn,
  type LogInWords,
  logInToAccount,
  main,
  newDetails,
  newPassword,
  open,
  productDomain,
  refuseToDelete,
} from "../support/accounts.ts";
import {
  bannerLink,
  chooseTestLanguage,
  expectAccessible,
  expectFitsSmallScreen,
  expectTabOrder,
  expectTranslated,
  holdForms,
  tabTo,
  testWords,
  translated,
  translations,
} from "../support/checks.ts";
import { expect, test } from "../support/connection.ts";
import { emailsTo, linkTo, newEmail, waitForEmails } from "../support/mail.ts";
import { announcement, productName, shown, supportEmail } from "../support/status.ts";

// SC-004, FR-013 and FR-012 for the pages of user story 1 of specs/003-profile-account-deletion:
// account deletion with the keyboard, assistive technology, small screens and the test language,
// and what the privacy policy says. The scenarios are in account-deletion.spec.ts.

// Each journey checks several states of a page.
test.describe.configure({ timeout: 120_000 });
// A control that is missing fails the test soon, and not only at the end of its time.
test.use({ actionTimeout: 10_000 });

// ---------------------------------------------------------------------------------------------
// The texts, by their message key, in English as "Pages of user story 1" in plan.md gives them

const english = {
  form_email: "Email address",
  form_password: "Password",
  form_show_password: "Show password",
  sign_up_display_name: "Display name",
  log_in_title: "Log in",
  log_in_stay: "Stay logged in",
  log_in_submit: "Log in",
  log_in_needed: "Log in to see your account.",
  account_title: "Your account",
  account_log_out: "Log out",
  account_delete_link: "Delete account",
  layout_account: "Account",
  delete_account_title: "Delete your account",
  delete_account_warning: "This deletes your account at once. You cannot undo it.",
  delete_account_removed_title: "What we delete now",
  delete_account_removed_details: "Your email address, display name and password",
  delete_account_removed_settings: "Your language and the terms that you accepted",
  delete_account_removed_sessions: "Your logins on all devices",
  delete_account_removed_links: "The links in our emails and the count of failed logins",
  delete_account_kept_title: "What we keep for a while",
  delete_account_kept_records:
    "Security records with IP addresses, until they are 90 days old. They are no longer linked to your account.",
  delete_account_kept_id:
    "The ID of your account and the time of deletion, for 30 days, so that a backup cannot bring the account back",
  delete_account_kept_backups: "Backups, which may hold your data for up to 30 days",
  delete_account_kept_limits: "The limits on emails to your address, for about an hour",
  delete_account_privacy: "Read more in the privacy policy",
  delete_account_password_hint: "Enter your password to confirm.",
  delete_account_submit: "Delete my account",
  delete_account_busy: "Deleting…",
  delete_account_back: "Back to your account",
  delete_account_wrong_password: "This is not your password. Please check it and try again.",
  delete_account_failed:
    "We could not confirm that your account was deleted. Please try again in a moment.",
  error_field_required: "Please fill this in.",
  error_field_password_too_long: "Please use at most 128 characters.",
  error_validation_failed: "Some details need a change. Please check them and try again.",
  error_login_locked: "Too many attempts. Please wait 15 minutes or reset your password.",
  forgot_password_title: "Reset your password",
  account_deleted_title: "Your account was deleted",
  account_deleted_text:
    "You are logged out on all devices. An email to confirm this is on its way.",
  error_page_home: "Go to the start page",
} as const;

type Words = Record<keyof typeof english, string> & LogInWords;

/** Looked up when a test runs, so a text that is missing fails that test and names its key. */
const inTestWords = (): Words =>
  testWords(
    Object.fromEntries(Object.keys(english).map((key) => [key, key])) as Record<
      keyof typeof english,
      string
    >,
  );

/** The message of the limit of one connection, which has a form for one minute and for more. */
function tooManyMessage(language: string): RegExp {
  const message = translations(language).error_too_many_requests_minutes as unknown as {
    match: Record<string, string>;
  }[];
  const forms = Object.values(message[0].match).map((form) =>
    form
      .split("{minutes}")
      .map((part) => part.replaceAll(/[.*+?^${}()|[\]\\]/g, "\\$&"))
      .join("\\d+"),
  );
  return new RegExp(`^(?:${forms.join("|")})$`);
}

// ---------------------------------------------------------------------------------------------
// What a player finds

const passwordInput = (page: Page, w: Words = english) =>
  main(page).getByLabel(w.form_password, { exact: true });
const submitButton = (page: Page, w: Words = english) => button(page, w.delete_account_submit);
const showButton = (page: Page, w: Words = english) => button(page, w.form_show_password);
const deleteLink = (page: Page, w: Words = english) => link(page, w.account_delete_link);
const footerControls = (page: Page) => page.getByRole("contentinfo").locator("a:focus");

const openDelete = (page: Page, w: Words = english, base = "") =>
  open(page, `${base}/account/delete`, w.delete_account_title);

async function logInAs(page: Page, account: Details, w: Words = english): Promise<void> {
  await open(page, "/log-in", w.log_in_title);
  await logIn(page, account, { w });
  await expectAccountPage(page, account, w);
}

async function onDeletePage(page: Page, browser: Browser): Promise<Details> {
  const account = await createAccount(browser);
  await logInToAccount(page, account);
  await openDelete(page);
  return account;
}

/** Sends the form with the keyboard, from the field, and waits for the answer of the server. */
async function enter(page: Page, password: string, w: Words = english): Promise<void> {
  const answered = page.waitForResponse((one) => one.request().method() === "POST");
  await passwordInput(page, w).fill(password);
  await passwordInput(page, w).press("Enter");
  await answered;
}

/** Sends login forms from this connection until its limit refuses one. */
async function useUpPasswordEntries(page: Page, baseURL: string): Promise<void> {
  let status = 401;
  for (let sent = 0; status === 401 && sent < 40; sent++) {
    const response = await page.request.post("/log-in", {
      form: { email: newEmail(), password: newPassword() },
      headers: { origin: baseURL, accept: "text/html" },
      maxRedirects: 0,
    });
    status = response.status();
  }
  expect(status, "status after the limit of password entries").toBe(429);
}

// ---------------------------------------------------------------------------------------------
// Every state of the pages, as a player comes to it

type Check = (page: Page, state: string) => Promise<void>;

async function deleteStates(
  page: Page,
  w: Words,
  check: Check,
  account: Details,
  baseURL: string,
  language: string,
): Promise<void> {
  await logInAs(page, account, w);
  await expect(deleteLink(page, w)).toBeVisible();
  await check(page, "account, with the link");

  await openDelete(page, w);
  await check(page, "delete, the form");

  await submitButton(page, w).click();
  await expect(main(page).getByText(w.error_field_required)).toBeVisible();
  await check(page, "delete, empty password");

  await passwordInput(page, w).fill("x".repeat(129));
  await submitButton(page, w).click();
  await expect(main(page).getByText(w.error_field_password_too_long)).toBeVisible();
  await check(page, "delete, password too long");

  await openDelete(page, w);
  await enter(page, "wrong-password-1", w);
  await expect(main(page).getByText(w.delete_account_wrong_password)).toBeVisible();
  await check(page, "delete, wrong password");

  await page.context().setOffline(true);
  await passwordInput(page, w).fill(account.password);
  await submitButton(page, w).click();
  await expect(shown(page, w.delete_account_failed)).toBeVisible();
  await check(page, "delete, failed");
  await page.context().setOffline(false);

  await openDelete(page, w);
  await passwordInput(page, w).fill("wrong-password-2");
  const network = await holdForms(page);
  try {
    await submitButton(page, w).click();
    await expect(button(page, w.delete_account_busy)).toBeVisible();
    await check(page, "delete, sending");
  } finally {
    network.release();
  }
  await expect(main(page).getByText(w.delete_account_wrong_password)).toBeVisible();
  await page.unrouteAll({ behavior: "wait" });

  // With the two above, five wrong passwords start the lock.
  for (let attempt = 3; attempt <= 5; attempt++) {
    await enter(page, `wrong-password-${attempt}`, w);
    await expect(passwordInput(page, w)).toHaveValue("");
  }
  await enter(page, account.password, w);
  await expect(main(page).getByText(w.error_login_locked)).toBeVisible();
  await expect(link(page, w.forgot_password_title)).toBeVisible();
  await check(page, "delete, locked");

  await openDelete(page, w);
  await useUpPasswordEntries(page, baseURL);
  await enter(page, account.password, w);
  await expect(main(page).getByText(tooManyMessage(language))).toBeVisible();
  await check(page, "delete, over the limit");

  await open(page, "/account-deleted", w.account_deleted_title);
  await expect(main(page).getByText(w.account_deleted_text)).toBeVisible();
  await check(page, "account deleted");
}

/** An account whose address is too long for one line. */
const longAccount = (browser: Browser) => {
  const email = `a-very-long-name-of-a-player-${crypto.randomUUID()}@a-long-domain-name.test.example`;
  return createAccount(browser, newDetails(email));
};

test("SC-004 account deletion: no accessibility errors in light and dark mode, and every state fits 320 pixels", async ({
  page,
  browser,
  baseURL,
}) => {
  await deleteStates(
    page,
    english,
    async (current, state) => {
      await test.step(state, async () => {
        await expectAccessible(current);
        await expectFitsSmallScreen(current, state);
      });
    },
    await longAccount(browser),
    baseURL!,
    "en",
  );
});

// ---------------------------------------------------------------------------------------------
// The texts and emails in the test language

test("FR-013 account deletion: every text is in the test language, also at 320 pixels", async ({
  page,
  context,
  baseURL,
  browser,
}) => {
  const account = await longAccount(browser);
  await chooseTestLanguage(context, baseURL!);
  await deleteStates(
    page,
    inTestWords(),
    async (current, state) => {
      await test.step(state, async () => {
        // Settings and what the player typed stay as they are in every language.
        await expectTranslated(current, state, [
          productName(),
          supportEmail(),
          productDomain(),
          account.email,
          account.displayName,
        ]);
        await expectFitsSmallScreen(current, state);
      });
    },
    account,
    baseURL!,
    "en-XA",
  );
});

const placeholders = (text: string) => (text.match(/\{[^}]*\}/g) ?? []).toSorted();

test("FR-013 the texts of account deletion and its email are in the translation files", () => {
  const source = translations("en");
  const changed = translations("en-XA");
  const emailTexts = {
    email_account_deleted_subject: "Your account was deleted",
    email_account_deleted_text: [
      "Your {productName} account with this email address was deleted.",
      "If you asked for this, you do not need to do anything.",
      "If you did not ask for this, write to us at {supportEmail}. Someone may know your password. Change it wherever else you use it, and also the password of your email account.",
    ].join("\n\n"),
  };

  for (const [key, text] of Object.entries({ ...english, ...emailTexts })) {
    // Marks of a link inside a text are not part of its words.
    const words = source[key]?.replaceAll(/\{[#/]\w+\}/g, "");
    expect.soft(words, `${key} in en.json`).toBe(text);
    expect.soft(changed[key] ?? "", `${key} in en-XA.json`).toMatch(/[\u00C0-\u017F]/);
    expect
      .soft(placeholders(changed[key] ?? ""), `placeholders of ${key}`)
      .toEqual(placeholders(source[key] ?? text));
  }
});

/** A text of a message file with its values, as an email has them. */
function filled(language: string, key: string): string {
  const text = language === "en-XA" ? translated(key) : translations(language)[key];
  expect(text, `${key} in ${language}.json`).toBeDefined();
  return Object.entries({
    productName: productName(),
    productDomain: productDomain(),
    supportEmail: supportEmail(),
  }).reduce((result, [name, value]) => result.replaceAll(`{${name}}`, value), text);
}

/** Waits for the final email in this language, and checks its subject and whole text. */
async function expectFinalEmail(address: string, language: string): Promise<void> {
  const subject = filled(language, "email_account_deleted_subject");
  const found = async () => (await emailsTo(address)).filter((email) => email.subject === subject);
  await expect
    .poll(async () => (await found()).length, {
      message: `the email "${subject}" in ${language} to ${address}`,
      timeout: 30_000,
    })
    .toBe(1);
  const [email] = await found();
  expect(email.text.replaceAll("\r\n", "\n").trim()).toBe(
    `${filled(language, "email_account_deleted_text")}\n\n${filled(language, "email_footer")}`,
  );
}

/** Sends the deletion form with the right password and waits for the page that says it is done. */
async function deleteWith(page: Page, password: string, w: Words = english): Promise<void> {
  await passwordInput(page, w).fill(password);
  await submitButton(page, w).click();
  await expect(heading(page)).toHaveText(w.account_deleted_title);
}

test("FR-013 the final email is in the language of the account, not of the page that asked", async ({
  page,
  context,
  baseURL,
  browser,
}) => {
  // An account that signed up in the test language.
  const testAccount = newDetails();
  await chooseTestLanguage(context, baseURL!);
  const signUp = testWords({
    title: "sign_up_title",
    email: "form_email",
    password: "form_password",
    name: "sign_up_display_name",
    submit: "sign_up_submit",
    sent: "check_email_title",
    confirmTitle: "confirm_email_title",
    confirm: "confirm_email_submit",
    confirmed: "log_in_confirmed",
  });
  const w = inTestWords();
  await open(page, "/sign-up", signUp.title);
  await main(page).getByLabel(signUp.email, { exact: true }).fill(testAccount.email);
  await main(page).getByLabel(signUp.password, { exact: true }).fill(testAccount.password);
  await main(page).getByLabel(signUp.name, { exact: true }).fill(testAccount.displayName);
  for (const box of await main(page).getByRole("checkbox").all()) await box.check();
  await button(page, signUp.submit).click();
  await expect(heading(page)).toHaveText(signUp.sent);
  const [confirmation] = await waitForEmails(testAccount.email);
  await open(page, linkTo(confirmation, "/confirm-email"), signUp.confirmTitle);
  await passwordInput(page, w).fill(testAccount.password);
  await button(page, signUp.confirm).click();
  await expect(main(page).getByText(signUp.confirmed)).toBeVisible();
  await logInAs(page, testAccount, w);
  await openDelete(page, w);
  await deleteWith(page, testAccount.password, w);
  await expectFinalEmail(testAccount.email, "en-XA");

  // The other way round: an English account that deletes from pages in the test language.
  const englishAccount = await createAccount(browser);
  await logInAs(page, englishAccount, w);
  await openDelete(page, w);
  await deleteWith(page, englishAccount.password, w);
  await expectFinalEmail(englishAccount.email, "en");
});

// ---------------------------------------------------------------------------------------------
// Only the keyboard

test("SC-004 the keyboard reaches every control of the deletion page in order, with a visible focus", async ({
  page,
  browser,
}) => {
  await onDeletePage(page, browser);
  // High enough that nothing scrolls between the two pictures of a control.
  await page.setViewportSize({ width: 1280, height: 1600 });
  await openDelete(page);
  await expectTabOrder(page, [
    ["product name", bannerLink(page, productName())],
    ["account link", bannerLink(page, english.layout_account)],
    ["privacy link", link(page, english.delete_account_privacy)],
    ["password", passwordInput(page)],
    ["show password button", showButton(page)],
    ["delete button", submitButton(page)],
    ["link back", link(page, english.delete_account_back)],
  ]);
  await page.keyboard.press("Tab");
  await expect(footerControls(page), "Tab after the link back reaches the footer").toHaveCount(1);
});

test("SC-004 the keyboard reaches every control of the page after a deletion, with a visible focus", async ({
  page,
}) => {
  await page.setViewportSize({ width: 1280, height: 1200 });
  await open(page, "/account-deleted", english.account_deleted_title);
  await expectTabOrder(page, [
    ["product name", bannerLink(page, productName())],
    ["account link", bannerLink(page, english.layout_account)],
    ["link to the start page", link(page, english.error_page_home)],
  ]);
  await page.keyboard.press("Tab");
  await expect(footerControls(page), "Tab after the link reaches the footer").toHaveCount(1);
});

test("SC-004 on the account page, the delete link follows Log out, with a visible focus", async ({
  page,
  browser,
}) => {
  const account = await createAccount(browser);
  await logInToAccount(page, account);
  await page.setViewportSize({ width: 1280, height: 1200 });
  const target = deleteLink(page);
  await expect(target).toHaveCount(1);
  const edges = (await target.boundingBox())!;
  const clip = {
    x: edges.x - 6,
    y: edges.y - 6,
    width: edges.width + 12,
    height: edges.height + 12,
  };
  const before = await page.screenshot({ clip, animations: "disabled" });

  await tabTo(page, button(page, english.account_log_out));
  await page.keyboard.press("Tab");

  await expect(target).toBeFocused();
  await expect
    .poll(async () => (await page.screenshot({ clip, animations: "disabled" })).equals(before), {
      message: "the delete link looks the same with and without focus",
    })
    .toBe(false);
});

for (const javaScript of [true, false]) {
  test.describe(javaScript ? "with JavaScript" : "without JavaScript", () => {
    test.use({ javaScriptEnabled: javaScript });

    test("SC-004 a player deletes the account with only the keyboard", async ({
      page,
      browser,
    }) => {
      const account = await createAccount(browser);
      await logInToAccount(page, account);
      await tabTo(page, deleteLink(page));
      await page.keyboard.press("Enter");
      await expect(heading(page)).toHaveText(english.delete_account_title);
      await page.waitForLoadState("networkidle");

      await tabTo(page, passwordInput(page));
      await page.keyboard.type(account.password);
      if (javaScript) {
        await page.keyboard.press("Tab");
        await expect(showButton(page)).toBeFocused();
        await page.keyboard.press("Space");
        await expect(passwordInput(page)).toHaveAttribute("type", "text");
        await page.keyboard.press("Space");
        await expect(passwordInput(page)).toHaveAttribute("type", "password");
      } else {
        await expect(showButton(page), "a button that would do nothing").toHaveCount(0);
      }
      await tabTo(page, submitButton(page));
      await page.keyboard.press("Enter");

      await expect(heading(page)).toHaveText(english.account_deleted_title);
      await page.waitForLoadState("networkidle");
      await tabTo(page, link(page, english.error_page_home));
      await page.keyboard.press("Enter");
      await expect.poll(() => new URL(page.url()).pathname).toBe("/");
    });
  });
}

// ---------------------------------------------------------------------------------------------
// Focus and announcement after an error

async function expectWrongField(field: Locator, message: string): Promise<void> {
  await expect(field).toBeFocused();
  await expect(field).toHaveAttribute("aria-invalid", "true");
  // The description of the field also holds its hint.
  await expect(field).toHaveAccessibleDescription(new RegExp(message.replaceAll(".", "\\.")));
}

test("SC-004 after a wrong field, focus moves to the password field, which is marked invalid", async ({
  page,
  browser,
}) => {
  await onDeletePage(page, browser);
  const field = passwordInput(page);
  await expect(field).toHaveAttribute("aria-invalid", "false");

  await test.step("empty", async () => {
    await submitButton(page).click();
    await expectWrongField(field, english.error_field_required);
  });
  await test.step("too long", async () => {
    await field.fill("x".repeat(129));
    await submitButton(page).focus();
    await page.keyboard.press("Enter");
    await expectWrongField(field, english.error_field_password_too_long);
  });
  await test.step("wrong password", async () => {
    await openDelete(page);
    await field.fill(newPassword());
    await submitButton(page).focus();
    await page.keyboard.press("Enter");
    await expectWrongField(field, english.delete_account_wrong_password);
    await expect(field).toHaveValue("");
  });
});

test("SC-004 when the deletion fails, the focus stays and the message is announced", async ({
  page,
  context,
  browser,
}) => {
  const account = await onDeletePage(page, browser);
  const field = passwordInput(page);

  await test.step("refused by the server, sent from the field", async () => {
    const allow = refuseToDelete(account.email);
    try {
      await enter(page, account.password);
      await expect(announcement(page)).toContainText(english.delete_account_failed);
      await expect(field).toBeFocused();
      await expect(field).toHaveAttribute("aria-invalid", "false");
    } finally {
      allow();
    }
  });
  await test.step("no connection, sent from the button", async () => {
    await openDelete(page);
    await context.setOffline(true);
    await field.fill(account.password);
    await submitButton(page).focus();
    await page.keyboard.press("Enter");
    await expect(announcement(page)).toContainText(english.delete_account_failed);
    await expect(submitButton(page)).toBeFocused();
    await context.setOffline(false);
  });
});

test("SC-004 the lock and the limit keep the focus and are announced", async ({
  page,
  browser,
  baseURL,
}) => {
  const account = await onDeletePage(page, browser);
  const field = passwordInput(page);
  for (let attempt = 1; attempt <= 5; attempt++) {
    await enter(page, `wrong-password-${attempt}`);
    await expect(field).toHaveValue("");
    await expect(field).toBeFocused();
  }

  await enter(page, account.password);
  await expect(announcement(page)).toContainText(english.error_login_locked);
  await expect(field).toBeFocused();
  await expect(field).toHaveValue("");

  await useUpPasswordEntries(page, baseURL!);
  await openDelete(page);
  await enter(page, account.password);
  await expect(announcement(page)).toContainText(tooManyMessage("en"));
  await expect(field).toBeFocused();
});

test("SC-004 while deleting, the password is hidden again and the focus stays", async ({
  page,
  browser,
}) => {
  const account = await onDeletePage(page, browser);
  await passwordInput(page).fill(account.password);
  await showButton(page).click();
  await expect(passwordInput(page)).toHaveAttribute("type", "text");
  const network = await holdForms(page);
  try {
    await passwordInput(page).press("Enter");
    await expect(button(page, english.delete_account_busy)).toBeVisible();
    await expect(passwordInput(page)).toHaveAttribute("type", "password");
    await expect(showButton(page)).toHaveAttribute("aria-pressed", "false");
    await expect(passwordInput(page)).toBeFocused();
  } finally {
    network.release();
  }
  await expect(heading(page)).toHaveText(english.account_deleted_title);
});

// ---------------------------------------------------------------------------------------------
// The button that deletes

test("SC-004 the button that deletes differs in more than colour, by its text, icon and border", async ({
  page,
  browser,
}) => {
  await onDeletePage(page, browser);
  const target = submitButton(page);

  await expect(target).toHaveAccessibleName(english.delete_account_submit);
  const icon = target.locator("svg:visible");
  await expect(icon).toHaveCount(1);
  await expect(icon).toHaveClass(/trash-2/);
  await expect(icon).toHaveAttribute("aria-hidden", "true");
  expect(await icon.boundingBox()).toMatchObject({ width: 20, height: 20 });
  await expect(target).toHaveCSS("border-top-style", "solid");
  await expect(target).toHaveCSS("border-top-width", "2px");
  // As every button of the app (WCAG 2.2 AA "Target size" asks for 24 pixels).
  expect((await target.boundingBox())!.height).toBeGreaterThanOrEqual(44);
});

// ---------------------------------------------------------------------------------------------
// The privacy policy (FR-012, "Privacy policy" in contracts/web.md)

/** The version of specs/002-accounts. The new one is a later date, which the developer chooses. */
const versionOf002 = "2026-12-25";

async function versionOn(page: Page, path: string, title: string): Promise<string> {
  await open(page, path, title);
  const found = await main(page)
    .getByText(/^Version \d{4}-\d{2}-\d{2}$/)
    .innerText();
  return found.replace("Version ", "");
}

test("FR-012 the privacy policy has a new version, the terms keep theirs, and the web app and the API agree", async ({
  page,
  browser,
}) => {
  const privacy = await versionOn(page, "/privacy", "Privacy policy");
  expect(privacy > versionOf002, `the version ${privacy} is later than ${versionOf002}`).toBe(true);
  expect(await versionOn(page, "/terms", "Terms of use")).toBe(versionOf002);

  await open(page, "/sign-up", "Sign up");
  await expect(page.locator("input[name=privacyVersion]")).toHaveValue(privacy);
  // A sign-up sends the version of the web app, and the API refuses any other than its own.
  await createAccount(browser);
});

/** Whether one of the texts has all of these. */
const some = (texts: string[], ...patterns: RegExp[]) =>
  texts.some((text) => patterns.every((pattern) => pattern.test(text)));

const says = (fact: string, found: boolean) => expect.soft(found, fact).toBe(true);

test("FR-012 the privacy policy says what a deletion removes, what is kept and for how long", async ({
  page,
}) => {
  await open(page, "/privacy", "Privacy policy");
  const paragraphs = await main(page).locator("section p").allInnerTexts();
  const sections = await main(page).locator("section").allInnerTexts();

  says(
    "a player can delete the account on the account page",
    paragraphs.some(
      (text) =>
        /delet/i.test(text) &&
        /account page|page of your account|[“"]Delete account[”"]|yourself/i.test(text) &&
        !/cannot|can’t|can't|ask us/i.test(text),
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
});
