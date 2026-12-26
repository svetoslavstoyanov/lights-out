import { readFileSync } from "node:fs";
import { join } from "node:path";
import { type BrowserContext, type Locator, type Page } from "@playwright/test";
import {
  acceptBox,
  ageBox,
  button,
  confirmWith,
  emailField,
  expireLinks,
  fillSignUp,
  heading,
  link,
  main,
  nameField,
  newDetails,
  newName,
  open,
  passwordField,
  productDomain,
  sentForms,
  signUp,
  signUpForLink,
  text,
} from "../support/accounts.ts";
import { expectNoAccessibilityViolations } from "../support/accessibility.ts";
import { repositoryRoot } from "../support/commands.ts";
import { expect, test } from "../support/connection.ts";
import { linkTo, newEmail, waitForEmails } from "../support/mail.ts";
import { announcement, offlineUrl, productName, supportEmail } from "../support/status.ts";

// SC-005 and FR-017 for the pages of user story 1, and how the form parts of "Form parts" in
// plan.md behave in a browser.

// Each journey checks several states of a page.
test.describe.configure({ timeout: 90_000 });

// ---------------------------------------------------------------------------------------------
// The texts in both languages

/** The message key of each text that these tests look for. */
const keys = {
  signUpTitle: "sign_up_title",
  signUp: "sign_up_submit",
  email: "form_email",
  password: "form_password",
  displayName: "sign_up_display_name",
  age: "sign_up_age",
  accept: "sign_up_accept",
  checkEmailTitle: "check_email_title",
  confirmTitle: "confirm_email_title",
  confirm: "confirm_email_submit",
  wrongPassword: "error_wrong_password",
  locked: "confirm_email_locked",
  failedTitle: "confirm_email_failed_title",
  used: "confirm_email_link_used",
  replaced: "error_link_replaced",
  expired: "error_link_expired",
  unknown: "confirm_email_link_unknown",
  newLinkTitle: "confirm_email_new_title",
  sendNewLink: "confirm_email_new_submit",
  newLinkSent: "confirm_email_new_sent",
  logInTitle: "log_in_title",
  confirmed: "log_in_confirmed",
  termsTitle: "terms_title",
  privacyTitle: "privacy_title",
  required: "error_field_required",
  invalidEmail: "error_field_invalid_email",
  nameTaken: "error_field_taken",
  tooCommon: "error_field_too_common",
  outdated: "error_field_outdated",
} as const;

type Words = Record<keyof typeof keys, string>;

const translations = (language: string): Record<string, string> =>
  JSON.parse(readFileSync(join(repositoryRoot, `apps/web/messages/${language}.json`), "utf8"));

function translated(key: string): string {
  const found = translations("en-XA")[key];
  expect(found, `${key} in en-XA.json`).toBeDefined();
  return found;
}

/** The test language, without the marks of the links inside a text. */
const testWords = (): Words =>
  Object.fromEntries(
    Object.entries(keys).map(([name, key]) => [
      name,
      translated(key).replaceAll(/\{[#/]\w+\}/g, ""),
    ]),
  ) as Words;

const chooseTestLanguage = (context: BrowserContext, url: string) =>
  context.addCookies([{ name: "PARAGLIDE_LOCALE", value: "en-XA", url }]);

const field = (page: Page, name: string) => main(page).getByLabel(name, { exact: true });
const box = (page: Page, name: string) => main(page).getByRole("checkbox", { name });

// ---------------------------------------------------------------------------------------------
// What is checked in each state

/** Every text of the page: its title, what is written in it and the names given in attributes. */
const textsOf = (page: Page) =>
  page.evaluate(() => {
    const found = [document.title];
    const walker = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);
    while (walker.nextNode()) {
      const parent = walker.currentNode.parentElement!;
      if (parent.closest("script, style, noscript, time") || !parent.checkVisibility()) continue;
      found.push(walker.currentNode.textContent!);
    }
    for (const element of document.body.querySelectorAll("*")) {
      for (const name of ["aria-label", "title", "alt", "placeholder"]) {
        found.push(element.getAttribute(name) ?? "");
      }
    }
    return found.map((one) => one.trim()).filter((one) => /\p{L}/u.test(one));
  });

async function expectTranslated(page: Page, state: string): Promise<void> {
  await expect(page.locator("html")).toHaveAttribute("lang", "en-XA");
  // Settings are not translated.
  const settings = [productName(), supportEmail(), productDomain()];
  const english = (await textsOf(page))
    .map((one) => settings.reduce((rest, setting) => rest.replaceAll(setting, ""), one))
    .filter((one) => /\p{L}/u.test(one) && !/[\u00C0-\u017F]/.test(one));
  expect(english, `English texts in the state "${state}"`).toEqual([]);
}

async function expectAccessible(page: Page): Promise<void> {
  for (const colorScheme of ["light", "dark"] as const) {
    await page.emulateMedia({ colorScheme, reducedMotion: "reduce" });
    // A colour halfway through a change would be measured wrongly.
    await page.evaluate(() => Promise.all(document.getAnimations().map((one) => one.finished)));
    await expectNoAccessibilityViolations(page);
  }
  await page.emulateMedia({ colorScheme: "light", reducedMotion: null });
}

/** WCAG 2.2 AA "Reflow" and "Resize text": 320 pixels wide, with normal and with 200% text. */
async function expectFitsSmallScreen(page: Page, state: string): Promise<void> {
  const before = page.viewportSize()!;
  await page.setViewportSize({ width: 320, height: 640 });
  const session = await page.context().newCDPSession(page);
  await session.send("Page.enable");
  const textSize = (size: number) =>
    session.send("Page.setFontSizes", { fontSizes: { standard: size, fixed: size } });

  for (const size of [16, 32]) {
    await textSize(size);
    await expect(page.locator("html")).toHaveCSS("font-size", `${size}px`);
    await expect
      .poll(() => page.evaluate(() => document.documentElement.scrollWidth), {
        message: `width of the content in the state "${state}" with ${size} px text`,
      })
      .toBeLessThanOrEqual(320);
    // Nothing that is cut off instead of scrolled to.
    const outside = await page.evaluate(() =>
      [
        ...document.querySelectorAll(
          "header a, footer a, main :is(h1,h2,p,li,label,input,button,a)",
        ),
      ]
        .filter((node) => {
          const edges = node.getBoundingClientRect();
          return edges.width > 1 && (edges.left < 0 || edges.right > 320);
        })
        .map((node) => node.outerHTML.slice(0, 80)),
    );
    expect(outside, `beyond the screen in the state "${state}" with ${size} px text`).toEqual([]);
  }
  await textSize(16);
  await session.detach();
  await page.setViewportSize(before);
}

type Check = (page: Page, state: string) => Promise<void>;

// ---------------------------------------------------------------------------------------------
// Every state of the pages, as a visitor comes to it

async function signUpStates(page: Page, w: Words, check: Check): Promise<void> {
  const holder = newDetails();
  const fill = async (details = newDetails()) => {
    await open(page, "/sign-up", w.signUpTitle);
    await field(page, w.email).fill(details.email);
    await field(page, w.password).fill(details.password);
    await field(page, w.displayName).fill(details.displayName);
    await box(page, w.age).check();
    await box(page, w.accept).check();
  };
  const send = () => button(page, w.signUp).click();

  await open(page, "/sign-up", w.signUpTitle);
  await check(page, "sign-up, empty");
  await send();
  await expect(main(page).getByText(w.required).first()).toBeVisible();
  await check(page, "sign-up, wrong details");

  await fill(holder);
  await send();
  await expect(heading(page)).toHaveText(w.checkEmailTitle);
  await check(page, "sign-up, sent");

  await fill({ ...newDetails(), displayName: holder.displayName });
  await send();
  await expect(main(page).getByText(w.nameTaken)).toBeVisible();
  await check(page, "sign-up, name taken");

  await fill({ ...newDetails(), password: "1q2w3e4r5t6y" });
  await send();
  await expect(main(page).getByText(w.tooCommon)).toBeVisible();
  await check(page, "sign-up, password too common");

  await fill();
  await page.route("**/sign-up**", async (route) => {
    if (route.request().method() !== "POST") return route.fallback();
    const body = route.request().postData()!;
    await route.continue({ postData: body.replaceAll(/\d{4}-\d{2}-\d{2}/g, "2000-01-01") });
  });
  await send();
  await expect(main(page).getByText(w.outdated)).toBeVisible();
  await check(page, "sign-up, terms changed");
  await page.unrouteAll({ behavior: "wait" });
}

async function confirmStates(page: Page, w: Words, check: Check): Promise<void> {
  // In the language of the page, which is chosen already.
  const details = newDetails();
  await signUpInAnyLanguage(page, w, details.email, details.password, details.displayName);
  const [email] = await waitForEmails(details.email);
  const confirmLink = linkTo(email, "/confirm-email");

  const send = async (password: string) => {
    const answered = page.waitForResponse((one) => one.request().method() === "POST");
    await field(page, w.password).fill(password);
    await button(page, w.confirm).click();
    await answered;
  };
  await open(page, confirmLink, w.confirmTitle);
  await check(page, "confirm, the form");
  await send("not-the-password-1");
  await expect(main(page).getByText(w.wrongPassword)).toBeVisible();
  await expect(field(page, w.password)).toHaveValue("");
  await check(page, "confirm, wrong password");

  // A lock counts by the address, so it needs an account of its own.
  const locked = newDetails();
  await signUpInAnyLanguage(page, w, locked.email, locked.password, locked.displayName);
  const [second] = await waitForEmails(locked.email);
  await open(page, linkTo(second, "/confirm-email"), w.confirmTitle);
  for (let attempt = 1; attempt <= 6; attempt++) {
    await send(`not-the-password-${attempt}`);
    await expect(field(page, w.password)).toHaveValue("");
  }
  await expect(main(page).getByText(w.locked)).toBeVisible();
  await check(page, "confirm, locked");

  await open(page, confirmLink, w.confirmTitle);
  await send(details.password);
  await expect(main(page).getByText(w.confirmed)).toBeVisible();
  await check(page, "log-in, confirmed");
  await page.goto(confirmLink);
  await expect(main(page).getByText(w.used)).toBeVisible();
  await check(page, "link used");
}

async function signUpInAnyLanguage(
  page: Page,
  w: Words,
  email: string,
  password: string,
  displayName: string,
): Promise<void> {
  await open(page, "/sign-up", w.signUpTitle);
  await field(page, w.email).fill(email);
  await field(page, w.password).fill(password);
  await field(page, w.displayName).fill(displayName);
  await box(page, w.age).check();
  await box(page, w.accept).check();
  await button(page, w.signUp).click();
  await expect(heading(page)).toHaveText(w.checkEmailTitle);
}

async function failedLinkStates(page: Page, w: Words, check: Check): Promise<void> {
  await page.goto("/confirm-email?token=not-a-link-of-ours");
  await expect(main(page).getByText(w.unknown)).toBeVisible();
  await check(page, "link unknown");

  const details = newDetails();
  await signUpInAnyLanguage(page, w, details.email, details.password, details.displayName);
  const [first] = await waitForEmails(details.email);
  await signUpInAnyLanguage(page, w, details.email, details.password, details.displayName);
  const [second] = await waitForEmails(details.email, 2);
  await page.goto(linkTo(first, "/confirm-email"));
  await expect(main(page).getByText(w.replaced)).toBeVisible();
  await check(page, "link replaced");

  expireLinks(details.email);
  await page.goto(linkTo(second, "/confirm-email"));
  await expect(main(page).getByText(w.expired)).toBeVisible();
  await check(page, "link expired");
}

async function newLinkStates(page: Page, w: Words, check: Check): Promise<void> {
  await open(page, "/confirm-email/new", w.newLinkTitle);
  await check(page, "new link, the form");
  await field(page, w.email).fill("name.example");
  await button(page, w.sendNewLink).click();
  await expect(main(page).getByText(w.invalidEmail)).toBeVisible();
  await check(page, "new link, wrong address");
  await field(page, w.email).fill(newEmail());
  await button(page, w.sendNewLink).click();
  await expect(main(page).getByText(w.newLinkSent)).toBeVisible();
  await check(page, "new link, sent");
}

async function legalPages(page: Page, w: Words, check: Check): Promise<void> {
  await open(page, "/terms", w.termsTitle);
  await check(page, "terms");
  await open(page, "/privacy", w.privacyTitle);
  await check(page, "privacy");
}

const journeys = [
  ["sign-up", signUpStates],
  ["confirming", confirmStates],
  ["links that fail", failedLinkStates],
  ["asking for a new link", newLinkStates],
  ["terms and privacy", legalPages],
] as const;

for (const [name, journey] of journeys) {
  test(`SC-005 ${name}: no accessibility errors, and every state fits 320 pixels`, async ({
    page,
  }) => {
    await journey(page, text, async (current, state) => {
      await test.step(state, async () => {
        await expectAccessible(current);
        await expectFitsSmallScreen(current, state);
      });
    });
  });

  test(`FR-017 ${name}: every text is in the test language, also at 320 pixels`, async ({
    page,
    context,
    baseURL,
  }) => {
    await chooseTestLanguage(context, baseURL!);
    await journey(page, testWords(), async (current, state) => {
      await test.step(state, async () => {
        await expectTranslated(current, state);
        await expectFitsSmallScreen(current, state);
      });
    });
  });
}

/** A text of the test language with its values, as an email has them. */
const filled = (key: string, values: Record<string, string> = {}) =>
  Object.entries({ productName: productName(), ...values }).reduce(
    (result, [name, value]) => result.replaceAll(`{${name}}`, value),
    translated(key),
  );

const plain = (email: { text: string }) => email.text.replaceAll("\r\n", "\n").trim();

test("FR-017 FR-018 the emails of a sign-up are in the language of the visitor", async ({
  page,
  context,
  baseURL,
}) => {
  await chooseTestLanguage(context, baseURL!);
  const w = testWords();
  const footer = () =>
    filled("email_footer", { productDomain: productDomain(), supportEmail: supportEmail() });

  const details = newDetails();
  await signUpInAnyLanguage(page, w, details.email, details.password, details.displayName);
  const [confirmation] = await waitForEmails(details.email);
  const confirmLink = linkTo(confirmation, "/confirm-email");
  expect(confirmation.subject).toBe(filled("email_confirm_subject"));
  expect(plain(confirmation)).toBe(
    `${filled("email_confirm_text", { displayName: details.displayName, link: confirmLink })}\n\n${footer()}`,
  );

  await open(page, confirmLink, w.confirmTitle);
  await field(page, w.password).fill(details.password);
  await button(page, w.confirm).click();
  await expect(main(page).getByText(w.confirmed)).toBeVisible();
  await signUpInAnyLanguage(page, w, details.email, details.password, newName());
  const [notice] = await waitForEmails(details.email, 2);
  expect(notice.subject).toBe(filled("email_account_exists_subject"));
  const links = {
    logInLink: linkTo(notice, "/log-in"),
    resetLink: linkTo(notice, "/forgot-password"),
  };
  expect(plain(notice)).toBe(`${filled("email_account_exists_text", links)}\n\n${footer()}`);
});

// ---------------------------------------------------------------------------------------------
// Only the keyboard

/** Presses Tab until the control has the focus. */
async function tabTo(page: Page, target: Locator): Promise<void> {
  await expect(target).toHaveCount(1);
  for (let presses = 0; presses < 30; presses++) {
    await page.keyboard.press("Tab");
    if (await target.evaluate((element) => element === document.activeElement)) return;
  }
  throw new Error(`The keyboard does not reach ${target}`);
}

/**
 * Tab reaches the skip link and then each control in turn, which then looks different, so that the
 * focus is seen. The pictures without focus are taken first, while the skip link covers nothing.
 */
async function expectTabOrder(page: Page, controls: [string, Locator][]): Promise<void> {
  const looks = [];
  for (const [name, control] of controls) {
    await expect(control, name).toHaveCount(1);
    await control.scrollIntoViewIfNeeded();
    const edges = (await control.boundingBox())!;
    // With room around the control for the focus ring.
    const clip = {
      x: Math.max(edges.x - 6, 0),
      y: Math.max(edges.y - 6, 0),
      width: edges.width + 12,
      height: edges.height + 12,
    };
    looks.push({ clip, before: await page.screenshot({ clip, animations: "disabled" }) });
  }
  await page.keyboard.press("Tab");
  await expect(skipLink(page), "Tab number 1 reaches the skip link").toBeFocused();
  for (const [index, [name, control]] of controls.entries()) {
    await page.keyboard.press("Tab");
    await expect(control, `Tab number ${index + 2} reaches the ${name}`).toBeFocused();
    const { clip, before } = looks[index];
    await expect
      .poll(async () => (await page.screenshot({ clip, animations: "disabled" })).equals(before), {
        message: `the ${name} looks the same with and without focus`,
      })
      .toBe(false);
  }
}

const skipLink = (page: Page) => page.getByRole("link", { name: "Skip to content" });
const bannerLink = (page: Page, name: string) =>
  page.getByRole("banner").getByRole("link", { name, exact: true });
const showPassword = (page: Page) => button(page, text.showPassword);

test("SC-005 the keyboard reaches every control of the sign-up page in order, with a visible focus", async ({
  page,
}) => {
  // High enough that nothing scrolls between the two pictures of a control.
  await page.setViewportSize({ width: 1280, height: 1400 });
  await open(page, "/sign-up", text.signUpTitle);
  await expectTabOrder(page, [
    ["product name", bannerLink(page, productName())],
    ["account link", bannerLink(page, "Account")],
    ["email address", emailField(page)],
    ["password", passwordField(page)],
    ["show password button", showPassword(page)],
    ["display name", nameField(page)],
    ["age checkbox", ageBox(page)],
    ["terms checkbox", acceptBox(page)],
    ["terms link", link(page, "terms of use")],
    ["privacy link", link(page, "privacy policy")],
    ["sign-up button", button(page, text.signUp)],
    ["log-in link", link(page, text.logIn)],
  ]);
});

test("SC-005 a visitor signs up, asks for a new link and confirms with only the keyboard", async ({
  page,
}) => {
  const details = newDetails();
  await open(page, "/sign-up", text.signUpTitle);
  await tabTo(page, emailField(page));
  await page.keyboard.type(details.email);
  await page.keyboard.press("Tab");
  await page.keyboard.type(details.password);
  await page.keyboard.press("Tab");
  await page.keyboard.press("Space");
  await expect(passwordField(page)).toHaveAttribute("type", "text");
  await page.keyboard.press("Enter");
  await expect(passwordField(page)).toHaveAttribute("type", "password");
  await page.keyboard.press("Tab");
  await page.keyboard.type(details.displayName);
  await page.keyboard.press("Tab");
  await page.keyboard.press("Space");
  await page.keyboard.press("Tab");
  await page.keyboard.press("Space");
  await tabTo(page, button(page, text.signUp));
  await page.keyboard.press("Enter");
  await expect(heading(page)).toHaveText(text.checkEmailTitle);
  await waitForEmails(details.email);

  await tabTo(page, link(page, text.askNew));
  await page.keyboard.press("Enter");
  await expect(heading(page)).toHaveText(text.newLinkTitle);
  await page.waitForLoadState("networkidle");
  await tabTo(page, emailField(page));
  await page.keyboard.type(details.email);
  await page.keyboard.press("Enter");
  await expect(main(page).getByText(text.newLinkSent)).toBeVisible();

  // The link of the newest email, opened as an email program opens it.
  const [email] = await waitForEmails(details.email, 2);
  await open(page, linkTo(email, "/confirm-email"), text.confirmTitle);
  await tabTo(page, passwordField(page));
  await page.keyboard.type(details.password);
  await page.keyboard.press("Enter");
  await expect(heading(page)).toHaveText(text.logInTitle);
});

test("SC-005 the keyboard follows the links of a link that fails", async ({ page }) => {
  await page.goto("/confirm-email", { waitUntil: "networkidle" });
  await expect(heading(page)).toHaveText(text.failedTitle);
  await tabTo(page, link(page, text.askNew));
  await page.keyboard.press("Tab");
  await expect(link(page, text.signUpAgain)).toBeFocused();
  await page.keyboard.press("Enter");
  await expect(heading(page)).toHaveText(text.signUpTitle);
});

// ---------------------------------------------------------------------------------------------
// Focus and announcement after an error

const invalid = (control: Locator, wrong: boolean) =>
  expect(control).toHaveAttribute("aria-invalid", `${wrong}`);

test("SC-005 after a failed check in the browser, focus moves to the first wrong field", async ({
  page,
}) => {
  await open(page, "/sign-up", text.signUpTitle);
  const fields = [emailField, passwordField, nameField, ageBox, acceptBox].map((of) => of(page));
  for (const one of fields) await invalid(one, false);
  const send = () => button(page, text.signUp).click();

  await send();
  await expect(emailField(page)).toBeFocused();
  for (const one of fields) await invalid(one, true);

  // Each field that is put right is no longer the first.
  const details = newDetails();
  await emailField(page).fill(details.email);
  await invalid(emailField(page), false);
  await send();
  await expect(passwordField(page)).toBeFocused();
  await passwordField(page).fill(details.password);
  await send();
  await expect(nameField(page)).toBeFocused();
  await nameField(page).fill(details.displayName);
  await send();
  await expect(ageBox(page)).toBeFocused();
  await ageBox(page).check();
  await send();
  await expect(acceptBox(page)).toBeFocused();
  await invalid(acceptBox(page), true);
});

test("SC-005 after a refusal by the server, focus moves to the first field with an error", async ({
  page,
}) => {
  const holder = newDetails();
  await signUp(page, holder);

  // The password has to be typed again, and it comes before the taken name.
  await open(page, "/sign-up", text.signUpTitle);
  await fillSignUp(page, { ...newDetails(), displayName: holder.displayName });
  await button(page, text.signUp).click();
  await expect(passwordField(page)).toBeFocused();
  await invalid(passwordField(page), true);
  await invalid(nameField(page), true);
  await invalid(emailField(page), false);

  await open(page, "/sign-up", text.signUpTitle);
  await fillSignUp(page, { ...newDetails(), password: "1q2w3e4r5t6y" });
  await button(page, text.signUp).click();
  await expect(passwordField(page)).toBeFocused();
  await invalid(passwordField(page), true);
});

test("SC-005 when the service cannot be reached, the message is announced", async ({ page }) => {
  await open(page, `${offlineUrl()}/sign-up`, text.signUpTitle);
  await fillSignUp(page, newDetails());
  await button(page, text.signUp).click();

  await expect(announcement(page)).toContainText(text.unreachable);
  // The password has to be typed again, so it is the first field with an error.
  await expect(passwordField(page)).toBeFocused();
});

test("SC-005 a wrong password and the lock keep the focus and are announced", async ({ page }) => {
  const details = newDetails();
  await open(page, await signUpForLink(page, details), text.confirmTitle);
  await invalid(passwordField(page), false);

  for (let attempt = 1; attempt <= 6; attempt++) {
    const answered = page.waitForResponse((one) => one.request().method() === "POST");
    await passwordField(page).fill(`wrong-password-${attempt}`);
    await passwordField(page).press("Enter");
    await answered;
    await expect(passwordField(page)).toHaveValue("");
    await expect(passwordField(page)).toBeFocused();
    await expect(announcement(page)).toContainText(attempt <= 5 ? text.wrongPassword : text.locked);
  }
});

test("SC-005 a link that fails only after sending moves focus to its heading", async ({
  page,
  context,
}) => {
  const details = newDetails();
  const confirmLink = await signUpForLink(page, details);
  await open(page, confirmLink, text.confirmTitle);
  const other = await context.newPage();
  await open(other, confirmLink, text.confirmTitle);
  await confirmWith(other, details.password);
  await expect(heading(other)).toHaveText(text.logInTitle);
  await other.close();

  await confirmWith(page, details.password);

  await expect(heading(page)).toHaveText(text.failedTitle);
  await expect(heading(page)).toBeFocused();
});

test("SC-005 the new link form announces that it has sent, and confirming is announced", async ({
  page,
}) => {
  const details = newDetails();
  const confirmLink = await signUpForLink(page, details);

  await open(page, "/confirm-email/new", text.newLinkTitle);
  await emailField(page).fill("name.example");
  await button(page, text.sendNewLink).click();
  await expect(emailField(page)).toBeFocused();
  await invalid(emailField(page), true);
  await emailField(page).fill(newEmail());
  await invalid(emailField(page), false);
  await button(page, text.sendNewLink).click();
  await expect(announcement(page)).toContainText(text.newLinkSent);

  await open(page, confirmLink, text.confirmTitle);
  await confirmWith(page, details.password);
  await expect(announcement(page)).toContainText(text.confirmed);
});

// ---------------------------------------------------------------------------------------------
// The form parts

async function expectShowAndHide(page: Page): Promise<void> {
  const toggle = showPassword(page);
  await passwordField(page).fill("something typed");
  await expect(passwordField(page)).toHaveAttribute("type", "password");
  await expect(toggle).toHaveAttribute("type", "button");
  await expect(toggle).toHaveAttribute("aria-pressed", "false");

  const sent = sentForms(page);
  await toggle.click();
  // The name stays, and `aria-pressed` tells the state.
  await expect(toggle).toHaveAttribute("aria-pressed", "true");
  await expect(passwordField(page)).toHaveAttribute("type", "text");
  await expect(passwordField(page)).toHaveValue("something typed");
  await toggle.click();
  await expect(toggle).toHaveAttribute("aria-pressed", "false");
  await expect(passwordField(page)).toHaveAttribute("type", "password");
  await expect(passwordField(page)).toHaveValue("something typed");
  expect(sent, "forms that the button sent").toEqual([]);
}

test("FR-017 a password can be shown and hidden again in both forms", async ({ page }) => {
  await open(page, "/sign-up", text.signUpTitle);
  await expectShowAndHide(page);

  await open(page, await signUpForLink(page, newDetails()), text.confirmTitle);
  await expectShowAndHide(page);
});

test.describe("without JavaScript", () => {
  test.use({ javaScriptEnabled: false });

  test("FR-017 there is no button to show a password, which would do nothing", async ({ page }) => {
    await open(page, "/sign-up", text.signUpTitle);
    await expect(passwordField(page)).toBeVisible();
    await expect(showPassword(page)).toHaveCount(0);

    await open(page, await signUpForLink(page, newDetails()), text.confirmTitle);
    await expect(passwordField(page)).toBeVisible();
    await expect(showPassword(page)).toHaveCount(0);
  });
});

/** Keeps every form that is sent waiting until `release`, as a very slow server would. */
async function holdForms(page: Page) {
  const { promise: gate, resolve: release } = Promise.withResolvers<void>();
  const sent: string[] = [];
  await page.route("**/*", async (route) => {
    if (route.request().method() !== "POST") return route.fallback();
    sent.push(route.request().url());
    await gate;
    await route.continue();
  });
  return { sent, release };
}

/** A busy button and a read-only field stay usable for the keyboard: neither is `disabled`. */
async function expectSending(page: Page, busy: string, inputs: Locator[]): Promise<void> {
  await expect(button(page, busy)).toHaveAttribute("aria-disabled", "true");
  await expect(button(page, busy)).not.toHaveAttribute("disabled");
  await expect(announcement(page)).toHaveText(busy);
  for (const input of inputs) {
    await expect(input).toHaveAttribute("readonly");
    await expect(input).not.toHaveAttribute("disabled");
  }
}

test("FR-017 while signing up, nothing can be changed or sent twice", async ({ page }) => {
  const details = newDetails();
  await open(page, "/sign-up", text.signUpTitle);
  await fillSignUp(page, details);
  await showPassword(page).click();
  await expect(passwordField(page)).toHaveAttribute("type", "text");
  const network = await holdForms(page);
  try {
    await nameField(page).press("Enter");

    await expectSending(page, text.signUpBusy, [
      emailField(page),
      passwordField(page),
      nameField(page),
    ]);
    await expect(nameField(page)).toBeFocused();
    // Hidden again, so that the browser does not keep it as ordinary text.
    await expect(passwordField(page)).toHaveAttribute("type", "password");
    await expect(showPassword(page)).toHaveAttribute("aria-pressed", "false");

    for (const [control, name] of [
      [ageBox(page), text.age],
      [acceptBox(page), "I accept the"],
    ] as const) {
      await expect(control).toHaveAttribute("aria-disabled", "true");
      await expect(control).not.toHaveAttribute("disabled");
      await control.focus();
      await page.keyboard.press("Space");
      await expect(control).toBeChecked();
      // At the start of the label, away from its links.
      await main(page)
        .locator("label")
        .filter({ hasText: name })
        .click({ position: { x: 16, y: 20 }, force: true });
      await expect(control).toBeChecked();
    }

    await emailField(page).press("Enter");
    await nameField(page).press("Enter");
    await button(page, text.signUpBusy).click({ force: true });
    await page.waitForTimeout(500);
    expect(network.sent, "forms that were sent").toHaveLength(1);
  } finally {
    network.release();
  }
  await expect(heading(page)).toHaveText(text.checkEmailTitle);
  await waitForEmails(details.email);
  expect(network.sent).toHaveLength(1);
});

test("FR-017 while confirming, the form is not sent twice", async ({ page }) => {
  const details = newDetails();
  await open(page, await signUpForLink(page, details), text.confirmTitle);
  await passwordField(page).fill(details.password);
  await showPassword(page).click();
  const network = await holdForms(page);
  try {
    await passwordField(page).press("Enter");
    await expectSending(page, text.confirmBusy, [passwordField(page)]);
    await expect(passwordField(page)).toBeFocused();
    await expect(passwordField(page)).toHaveAttribute("type", "password");
    await passwordField(page).press("Enter");
    await button(page, text.confirmBusy).click({ force: true });
    await page.waitForTimeout(500);
    expect(network.sent, "forms that were sent").toHaveLength(1);
  } finally {
    network.release();
  }
  await expect(heading(page)).toHaveText(text.logInTitle);
});

test("FR-017 while asking for a new link, the form is not sent twice", async ({ page }) => {
  await open(page, "/confirm-email/new", text.newLinkTitle);
  await emailField(page).fill(newEmail());
  const network = await holdForms(page);
  try {
    await emailField(page).press("Enter");
    await expectSending(page, text.sendNewLinkBusy, [emailField(page)]);
    await expect(emailField(page)).toBeFocused();
    await emailField(page).press("Enter");
    await button(page, text.sendNewLinkBusy).click({ force: true });
    await page.waitForTimeout(500);
    expect(network.sent, "forms that were sent").toHaveLength(1);
  } finally {
    network.release();
  }
  await expect(main(page).getByText(text.newLinkSent)).toBeVisible();
});

test("FR-017 while sending, the sign-up page has no accessibility errors", async ({ page }) => {
  await open(page, "/sign-up", text.signUpTitle);
  await fillSignUp(page, newDetails());
  const network = await holdForms(page);
  try {
    await button(page, text.signUp).click();
    await expect(button(page, text.signUpBusy)).toBeVisible();
    await expectAccessible(page);
    await expectFitsSmallScreen(page, "sign-up, sending");
  } finally {
    network.release();
  }
});
