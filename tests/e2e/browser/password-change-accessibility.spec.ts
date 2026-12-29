import { type Browser, type Page } from "@playwright/test";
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
  useUpPasswordEntries,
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
  tooManyMessage,
  translations,
} from "../support/checks.ts";
import { expect, test } from "../support/connection.ts";
import { announcement, productName, shown, supportEmail } from "../support/status.ts";

// SC-004, FR-012 and FR-013 for user story 2 of specs/003-profile-account-deletion: the password
// change with the keyboard, assistive technology, small screens and the test language, and what the
// privacy policy says. The scenarios are in password-change.spec.ts.

// Each journey checks several states of a page.
test.describe.configure({ timeout: 120_000 });
// A control that is missing fails the test soon, and not only at the end of its time.
test.use({ actionTimeout: 10_000 });

// ---------------------------------------------------------------------------------------------
// The texts, by their message key, in English as "Pages of user story 2" in plan.md gives them

const english = {
  form_email: "Email address",
  form_password: "Password",
  sign_up_display_name: "Display name",
  log_in_title: "Log in",
  log_in_stay: "Stay logged in",
  log_in_submit: "Log in",
  account_title: "Your account",
  account_log_out: "Log out",
  account_log_out_failed:
    "We could not log you out, so you may still be logged in. Please try again in a moment.",
  account_delete_link: "Delete account",
  account_password_link: "Change password",
  account_password_changed: "Your password was changed. Your other devices are logged out.",
  layout_account: "Account",
  change_password_title: "Change your password",
  change_password_text:
    "When you save it, you are logged out on all other devices. You stay logged in here. Reset links that you have not used stop working.",
  form_all_required: "All fields are required.",
  change_password_current: "Current password",
  change_password_show_current: "Show current password",
  reset_password_new: "New password",
  form_password_hint: "Use at least 12 characters.",
  change_password_show_new: "Show new password",
  reset_password_submit: "Save new password",
  reset_password_busy: "Saving…",
  delete_account_back: "Back to your account",
  change_password_wrong_password:
    "This is not your current password. Please check it and try again.",
  change_password_failed:
    "We could not confirm that your password was changed. Please try again in a moment. If you are then asked to log in, try your new password first.",
  error_field_required: "Please fill this in.",
  error_field_password_too_short: "Please use at least 12 characters.",
  error_validation_failed: "Some details need a change. Please check them and try again.",
  error_login_locked: "Too many attempts. Please wait 15 minutes or reset your password.",
  forgot_password_title: "Reset your password",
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

// ---------------------------------------------------------------------------------------------
// What a player finds

const currentInput = (page: Page, w: Words = english) =>
  main(page).getByLabel(w.change_password_current, { exact: true });
const newInput = (page: Page, w: Words = english) =>
  main(page).getByLabel(w.reset_password_new, { exact: true });
const submitButton = (page: Page, w: Words = english) => button(page, w.reset_password_submit);

const openChange = (page: Page, w: Words = english) =>
  open(page, "/account/password", w.change_password_title);

async function logInAs(page: Page, account: Details, w: Words = english): Promise<void> {
  await open(page, "/log-in", w.log_in_title);
  await logIn(page, account, { w });
  await expectAccountPage(page, account, w);
}

async function fill(page: Page, current: string, next: string, w: Words = english): Promise<void> {
  await currentInput(page, w).fill(current);
  await newInput(page, w).fill(next);
}

/** Sends the form with the keyboard, from a field, and waits for the answer of the server. */
async function enter(page: Page, current: string, next: string, w: Words = english): Promise<void> {
  const answered = page.waitForResponse((one) => one.request().method() === "POST");
  await fill(page, current, next, w);
  await newInput(page, w).press("Enter");
  await answered;
}

/** An account whose address is too long for one line. */
const longAccount = (browser: Browser) => {
  const email = `a-very-long-name-of-a-player-${crypto.randomUUID()}@a-long-domain-name.test.example`;
  return createAccount(browser, newDetails(email));
};

// ---------------------------------------------------------------------------------------------
// Every state of the pages, as a player comes to it

type Check = (state: string) => Promise<void>;

async function passwordStates(
  page: Page,
  w: Words,
  check: Check,
  account: Details,
  baseURL: string,
  language: string,
): Promise<void> {
  const next = newPassword();
  const atField = (message: string) => expect(main(page).getByText(message).first()).toBeVisible();

  await logInAs(page, account, w);
  await expect(link(page, w.account_password_link)).toBeVisible();
  await check("account, with the link");

  await openChange(page, w);
  await check("password, the form");

  await submitButton(page, w).click();
  await atField(w.error_field_required);
  await check("password, empty fields");

  await fill(page, "wrong-password-0", "short", w);
  await submitButton(page, w).click();
  await atField(w.error_field_password_too_short);
  await check("password, new password refused");

  await openChange(page, w);
  await enter(page, "wrong-password-0", next, w);
  await atField(w.change_password_wrong_password);
  await check("password, wrong current password");

  await page.context().setOffline(true);
  await fill(page, account.password, next, w);
  await submitButton(page, w).click();
  await expect(shown(page, w.change_password_failed)).toBeVisible();
  await check("password, failed");
  await page.context().setOffline(false);

  await openChange(page, w);
  await fill(page, "wrong-password-0", next, w);
  const network = await holdForms(page);
  try {
    await submitButton(page, w).click();
    await expect(button(page, w.reset_password_busy)).toBeVisible();
    await check("password, sending");
  } finally {
    network.release();
  }
  await atField(w.change_password_wrong_password);
  await page.unrouteAll({ behavior: "wait" });

  await enter(page, account.password, next, w);
  await expect(shown(page, w.account_password_changed)).toBeVisible();
  await check("account, password changed");

  // A failed logout takes the place of that message.
  await page.context().setOffline(true);
  await button(page, w.account_log_out).click();
  await expect(shown(page, w.account_log_out_failed)).toBeVisible();
  await expect(shown(page, w.account_password_changed)).toHaveCount(0);
  await page.context().setOffline(false);

  // The success cleared the failed attempts, so five more start the lock.
  await openChange(page, w);
  for (let attempt = 1; attempt <= 5; attempt++) {
    await enter(page, `wrong-password-${attempt}`, next, w);
    await expect(currentInput(page, w)).toHaveValue("");
    await atField(w.change_password_wrong_password);
  }
  await enter(page, next, newPassword(), w);
  await expect(main(page).getByText(w.error_login_locked)).toBeVisible();
  await expect(link(page, w.forgot_password_title)).toBeVisible();
  await check("password, locked");

  await openChange(page, w);
  await useUpPasswordEntries(page, baseURL);
  await enter(page, next, newPassword(), w);
  await expect(main(page).getByText(tooManyMessage(language))).toBeVisible();
  await check("password, over the limit");
}

test("SC-004 password change: no accessibility errors in light and dark mode, and every state fits 320 pixels", async ({
  page,
  browser,
  baseURL,
}) => {
  await passwordStates(
    page,
    english,
    (state) =>
      test.step(state, async () => {
        await expectAccessible(page);
        await expectFitsSmallScreen(page, state);
      }),
    await longAccount(browser),
    baseURL!,
    "en",
  );
});

test("FR-013 password change: every text is in the test language, also at 320 pixels", async ({
  page,
  context,
  baseURL,
  browser,
}) => {
  const account = await longAccount(browser);
  await chooseTestLanguage(context, baseURL!);
  await passwordStates(
    page,
    inTestWords(),
    (state) =>
      test.step(state, async () => {
        // Settings and what the player typed stay as they are in every language.
        await expectTranslated(page, state, [
          productName(),
          supportEmail(),
          productDomain(),
          account.email,
          account.displayName,
        ]);
        await expectFitsSmallScreen(page, state);
      }),
    account,
    baseURL!,
    "en-XA",
  );
});

const placeholders = (text: string) => (text.match(/\{[^}]*\}/g) ?? []).toSorted();

test("FR-013 the texts of the password change and its email are in the translation files", () => {
  const source = translations("en");
  const changed = translations("en-XA");
  const emailTexts = {
    email_password_changed_subject: "Your password was changed",
    email_password_changed_text: [
      "The password of your {productName} account was changed. Your account was logged out on all other devices.",
      "If this was you, you do not need to do anything.",
      "If this was not you, set a new password now:",
      "{resetLink}",
      "Also change the password of your email account, because someone else may be able to read your emails.",
    ].join("\n\n"),
  };

  for (const [key, text] of Object.entries({ ...english, ...emailTexts })) {
    expect.soft(source[key]?.replaceAll(/\{[#/]\w+\}/g, ""), `${key} in en.json`).toBe(text);
    expect.soft(changed[key] ?? "", `${key} in en-XA.json`).toMatch(/[\u00C0-\u017F]/);
    expect
      .soft(placeholders(changed[key] ?? ""), `placeholders of ${key}`)
      .toEqual(placeholders(source[key] ?? text));
  }
});

// ---------------------------------------------------------------------------------------------
// Only the keyboard

test("SC-004 a player changes the password with only the keyboard, in order, with the focus where it helps", async ({
  page,
  context,
  browser,
}) => {
  const account = await createAccount(browser);
  await logInToAccount(page, account);
  // High enough that nothing scrolls between the two pictures of a control.
  await page.setViewportSize({ width: 1280, height: 1600 });
  const header: [string, ReturnType<typeof bannerLink>][] = [
    ["product name", bannerLink(page, productName())],
    ["account link", bannerLink(page, english.layout_account)],
  ];
  const current = currentInput(page);
  const next = newInput(page);
  const showCurrent = button(page, english.change_password_show_current);
  const showNew = button(page, english.change_password_show_new);
  const submit = submitButton(page);
  const password = newPassword();

  await test.step("the account page", async () => {
    await open(page, "/account", english.account_title);
    await expectTabOrder(page, [
      ...header,
      ["link to change the name", link(page, "Change display name")],
      ["link to change the password", link(page, english.account_password_link)],
      ["logout button", button(page, english.account_log_out)],
      ["delete link", link(page, english.account_delete_link)],
    ]);
    await open(page, "/account", english.account_title);
    await tabTo(page, link(page, english.account_password_link));
    await page.keyboard.press("Enter");
    await expect(heading(page)).toHaveText(english.change_password_title);
  });

  await test.step("the order of the form", async () => {
    await openChange(page);
    await expectTabOrder(page, [
      ...header,
      ["current password", current],
      ["button to show the current password", showCurrent],
      ["new password", next],
      ["button to show the new password", showNew],
      ["save button", submit],
      ["link back", link(page, english.delete_account_back)],
    ]);
    await page.keyboard.press("Tab");
    await expect(
      page.getByRole("contentinfo").locator("a:focus"),
      "Tab after the link back reaches the footer",
    ).toHaveCount(1);
  });

  await test.step("each show button shows its own field", async () => {
    await openChange(page);
    await tabTo(page, showCurrent);
    await page.keyboard.press("Space");
    await expect(current).toHaveAttribute("type", "text");
    await expect(next).toHaveAttribute("type", "password");
  });

  await test.step("both wrong: the focus goes to the first field", async () => {
    await openChange(page);
    await submit.focus();
    await page.keyboard.press("Enter");
    await expect(current).toBeFocused();
    await expect(current).toHaveAttribute("aria-invalid", "true");
    await expect(current).toHaveAccessibleDescription(english.error_field_required);
  });

  await test.step("a wrong new password gets the focus", async () => {
    await current.fill(account.password);
    await next.fill("short");
    await current.press("Enter");
    await expect(next).toBeFocused();
    await expect(next).toHaveAttribute("aria-invalid", "true");
  });

  await test.step("a wrong current password gets the focus", async () => {
    await openChange(page);
    await fill(page, newPassword(), password);
    await submit.focus();
    await page.keyboard.press("Enter");
    await expect(current).toBeFocused();
    await expect(current).toHaveAccessibleDescription(english.change_password_wrong_password);
    await expect(current).toHaveValue("");
    await expect(next).toHaveValue("");
  });

  await test.step("a failure keeps the focus and is announced", async () => {
    await openChange(page);
    await context.setOffline(true);
    await fill(page, account.password, password);
    await submit.focus();
    await page.keyboard.press("Enter");
    await expect(announcement(page)).toContainText(english.change_password_failed);
    await expect(submit).toBeFocused();
    await context.setOffline(false);
  });

  await test.step("the change, which is announced on the account page", async () => {
    await openChange(page);
    await tabTo(page, current);
    await page.keyboard.type(account.password);
    await page.keyboard.press("Tab");
    await page.keyboard.press("Tab");
    await expect(next).toBeFocused();
    await page.keyboard.type(password);
    await page.keyboard.press("Enter");
    await expect(shown(page, english.account_password_changed)).toBeVisible();
    await expect(announcement(page)).toContainText(english.account_password_changed);
  });
});

// ---------------------------------------------------------------------------------------------
// The privacy policy (FR-012, "Privacy policy" in contracts/web.md). Its version is tested with the
// deletion.

/** Whether one of the texts has all of these. */
const some = (texts: string[], ...patterns: RegExp[]) =>
  texts.some((text) => patterns.every((pattern) => pattern.test(text)));

/** "changes a password", "resets or changes a password", "a password change" and the like. */
const passwordChange =
  /chang\w* (or reset\w* )?(a|the|their|your|its) password|reset\w* or chang\w* (a|the|their|your) password|password change/i;

const says = (fact: string, found: boolean) => expect.soft(found, fact).toBe(true);

test("FR-012 the privacy policy says what a password change does to sessions, records and limits", async ({
  page,
}) => {
  await open(page, "/privacy", "Privacy policy");
  const paragraphs = await main(page).locator("section p").allInnerTexts();

  says(
    "a password change ends the other sessions",
    some(paragraphs, /session/i, /password/i, /chang/i, /other|another|elsewhere/i),
  );
  says(
    "a password change is among what is recorded",
    some(paragraphs, /we record/i, passwordChange),
  );
  says(
    "the current password entered for a change counts towards the lock",
    some(paragraphs, /current password/i, /lock/i, /chang/i),
  );
});
