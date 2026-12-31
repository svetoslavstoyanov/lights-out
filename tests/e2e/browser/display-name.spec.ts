import { type Browser, type BrowserContext, type Page } from "@playwright/test";
import {
  button,
  createAccount,
  type Details,
  errorTitle,
  expectAccountPage,
  heading,
  inOwnBrowser,
  link,
  logIn,
  logInElsewhere,
  logInToAccount,
  main,
  newDetails,
  newName,
  open,
  pageTitle,
  productDomain,
  randomHex,
  sentForms,
  signUp,
  text,
  useUpNameChanges,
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
import { connectionHeaders, expect, test } from "../support/connection.ts";
import { formOf, sendFromOtherWebsite } from "../support/other-website.ts";
import {
  announcement,
  offlineUrl,
  productName,
  shown,
  supportEmail,
  value,
} from "../support/status.ts";

// User story 3 of specs/003-profile-account-deletion, as a player meets it, with the texts of
// "Pages of user story 3" in plan.md: the scenarios, SC-004, FR-011, FR-012 and FR-013. The field
// codes, the records, two players who take one name at once and the details of the limit are in the
// API tests.

test.describe.configure({ timeout: 90_000 });
// A control that is missing fails the test soon, and not only at the end of its time.
test.use({ actionTimeout: 10_000 });

// ---------------------------------------------------------------------------------------------
// The texts, by their message key

const english = {
  form_email: "Email address",
  form_password: "Password",
  log_in_title: "Log in",
  log_in_stay: "Stay logged in",
  log_in_submit: "Log in",
  account_title: "Your account",
  account_log_out: "Log out",
  account_log_out_failed:
    "We could not log you out, so you may still be logged in. Please try again in a moment.",
  account_delete_link: "Delete account",
  account_password_link: "Change password",
  account_display_name_link: "Change display name",
  account_display_name_changed: "Your display name was saved.",
  layout_account: "Account",
  change_display_name_title: "Change your display name",
  change_display_name_text: "When you save a new name, your old one is free for others at once.",
  sign_up_display_name: "Display name",
  sign_up_display_name_hint: "3 to 20 characters: letters a-z, digits, - and _.",
  change_display_name_submit: "Save new name",
  reset_password_busy: "Saving…",
  delete_account_back: "Back to your account",
  change_display_name_failed:
    "We could not confirm that your display name was changed. Please try again in a moment.",
  error_field_required: "Please fill this in.",
  error_field_display_name_too_short: "Please use at least 3 characters.",
  error_field_display_name_too_long: "Please use at most 20 characters.",
  error_field_display_name_invalid_characters:
    "Please use only the letters a-z and A-Z, digits, and single hyphens (-) or underscores (_) between them.",
  error_field_taken: "This display name is already taken. Please choose another one.",
  error_validation_failed: "Some details need a change. Please check them and try again.",
} as const;

type Words = Record<keyof typeof english, string>;

/** Looked up when a test runs, so a text that is missing fails that test and names its key. */
const inTestWords = (): Words =>
  testWords(
    Object.fromEntries(Object.keys(english).map((key) => [key, key])) as Record<
      keyof typeof english,
      string
    >,
  );

// ---------------------------------------------------------------------------------------------
// What a player finds and does

const nameInput = (page: Page, w: Words = english) =>
  main(page).getByLabel(w.sign_up_display_name, { exact: true });
const submitButton = (page: Page, w: Words = english) => button(page, w.change_display_name_submit);
const nameLink = (page: Page, w: Words = english) => link(page, w.account_display_name_link);
const shownName = (page: Page, w: Words = english) => value(main(page), w.sign_up_display_name);

const openChange = (page: Page, w: Words = english) =>
  open(page, "/account/display-name", w.change_display_name_title);

/** Types a name into the form that is open, sends it with Enter and waits for the answer. */
async function send(page: Page, name: string, w: Words = english): Promise<void> {
  const answered = page.waitForResponse((one) => one.request().method() === "POST");
  await nameInput(page, w).fill(name);
  await nameInput(page, w).press("Enter");
  await answered;
}

const expectAddress = (page: Page, expected: Record<string, string>) =>
  expect
    .poll(
      () => {
        const url = new URL(page.url());
        return { path: url.pathname, ...Object.fromEntries(url.searchParams) };
      },
      { message: "the address of the page" },
    )
    .toEqual(expected);

/** The account page after a change, with its message and the name. */
async function expectSaved(page: Page, name: string): Promise<void> {
  await expect(shown(page, english.account_display_name_changed)).toBeVisible();
  await expectAddress(page, { path: "/account", done: "name" });
  await expect(heading(page)).toHaveText(english.account_title);
  await expect(page).toHaveTitle(pageTitle(english.account_title));
  await expect(shownName(page)).toHaveText(name);
}

/** The login page that the private page leads to without a session. */
async function expectAskedToLogIn(page: Page): Promise<void> {
  await expect(heading(page)).toHaveText(text.logInTitle);
  await expectAddress(page, { path: "/log-in", next: "/account/display-name" });
  await expect(shown(page, "Log in to see your account.")).toBeVisible();
}

/** The form after a try that was refused: what was typed is still there. */
async function expectRefused(page: Page, typed: string): Promise<void> {
  await expect(page).toHaveTitle(errorTitle(english.change_display_name_title));
  await expectAddress(page, { path: "/account/display-name" });
  await expect(nameInput(page)).toHaveValue(typed);
}

/** The field shows these problems, and the form says that something needs a change. */
async function expectFieldError(page: Page, typed: string, ...messages: string[]) {
  // The description of the field also holds its hint.
  for (const message of messages) {
    await expect(nameInput(page)).toHaveAccessibleDescription(
      new RegExp(message.replaceAll(/[.*+?^${}()|[\]\\]/g, "\\$&")),
    );
  }
  await expect(nameInput(page)).toHaveAttribute("aria-invalid", "true");
  await expect(shown(page, english.error_validation_failed)).toBeVisible();
  await expectRefused(page, typed);
}

/** A name that another player has, because someone signed up with it. */
async function signUpElsewhere(browser: Browser, details = newDetails()): Promise<string> {
  await inOwnBrowser(browser, (page) => signUp(page, details));
  return details.displayName;
}

/** Sends the form to the second web server, whose API has nothing listening, with the same cookie. */
async function cutOffApi(page: Page): Promise<void> {
  await page.route("**/account/display-name**", async (route) => {
    const request = route.request();
    if (request.method() !== "POST") return route.fallback();
    const url = new URL(request.url());
    const origin = offlineUrl();
    const response = await route.fetch({
      url: `${origin}${url.pathname}${url.search}`,
      headers: { ...(await request.allHeaders()), origin, host: new URL(origin).host },
      maxRedirects: 0,
    });
    expect(response.status(), "not refused as a form of another website").not.toBe(403);
    await route.fulfill({ response });
  });
}

/** Ends the session on the server, while the browser goes on to send its cookie. */
async function endSession(context: BrowserContext): Promise<void> {
  const cookies = await context.cookies();
  const other = await context.newPage();
  await open(other, "/account", english.account_title);
  await button(other, english.account_log_out).click();
  await expect.poll(() => new URL(other.url()).pathname).toBe("/");
  await other.close();
  await context.addCookies(cookies);
}

// ---------------------------------------------------------------------------------------------
// The scenarios, each with and without JavaScript

for (const javaScript of [true, false]) {
  test.describe(javaScript ? "with JavaScript" : "without JavaScript", () => {
    test.use({ javaScriptEnabled: javaScript });

    // That the old name is free is the same with and without JavaScript, so one run checks it.
    test(`US3-AS1 ${javaScript ? "US3-AS4 " : ""}a free name is saved and shown everywhere in place of the old one${javaScript ? ", which another person can then take" : ""}`, async ({
      page,
      browser,
    }) => {
      const account = await createAccount(browser);
      const old = account.displayName;
      const next = newName();
      await logInToAccount(page, account);
      const other = await logInElsewhere(browser, account);

      await test.step("the account page links to the form, above the password link", async () => {
        const target = nameLink(page);
        await expect(target).toHaveAttribute("href", /\/account\/display-name$/);
        const top = (await target.boundingBox())!.y;
        const card = (await main(page).getByText(account.email).boundingBox())!;
        expect(top, "below the card").toBeGreaterThan(card.y + card.height);
        const password = (await link(page, english.account_password_link).boundingBox())!;
        expect(top, "above the password link").toBeLessThan(password.y);
        await expect(shown(page, english.account_display_name_changed)).toHaveCount(0);
        if (javaScript) {
          const asked: string[] = [];
          page.on("request", (request) => asked.push(new URL(request.url()).pathname));
          await target.hover();
          // Longer than the app waits before it reacts to a pointer that stays.
          await page.waitForTimeout(500);
          expect(
            asked.filter((path) => path.startsWith("/account/display-name")),
            "requests after only pointing at the link",
          ).toEqual([]);
        }
        await target.click();
        await expect(heading(page)).toHaveText(english.change_display_name_title);
        await expectAddress(page, { path: "/account/display-name" });
      });

      await test.step("change, sent with Enter", async () => {
        await expect(nameInput(page)).toHaveValue(old);
        await send(page, next);
        await expectSaved(page, next);
        expect(await page.content(), "the old name").not.toContain(old);
        await expect(shown(page, old)).toHaveCount(0);
      });

      await test.step("the new name in the form, in another browser and after a new login", async () => {
        await open(page, "/account", english.account_title);
        await expect(shown(page, english.account_display_name_changed)).toHaveCount(0);
        await open(page, "/account?done=other", english.account_title);
        await expect(shown(page, english.account_display_name_changed)).toHaveCount(0);
        await openChange(page);
        await expect(nameInput(page)).toHaveValue(next);

        await other.page.reload({ waitUntil: "networkidle" });
        await expect(shownName(other.page)).toHaveText(next);
        await button(other.page, english.account_log_out).click();
        await expect.poll(() => new URL(other.page.url()).pathname).toBe("/");
        await logInToAccount(other.page, { ...account, displayName: next });
        await other.context.close();
      });

      await test.step("only the upper and lower case, and then no change at all", async () => {
        const upper = next.toUpperCase();
        expect(upper, "a name that differs in case").not.toBe(next);
        await send(page, upper);
        await expectSaved(page, upper);
        await openChange(page);
        await expect(nameInput(page)).toHaveValue(upper);
        await send(page, upper);
        await expectSaved(page, upper);
      });

      if (javaScript) {
        await test.step("US3-AS4 another person signs up with the old name", async () => {
          await signUpElsewhere(browser, { ...newDetails(), displayName: old });
        });
      }
    });

    test("US3-AS2 US3-AS3 a taken, reserved or invalid name is refused at the field and stays typed, and without a session nothing changes", async ({
      page,
      context,
      browser,
    }) => {
      const account = await createAccount(browser);
      const another = await createAccount(browser);
      // Held for a week, because someone signed up again with the address of an account.
      const reserved = await signUpElsewhere(browser, newDetails(another.email));

      await test.step("without a session, the page asks to log in and leads back", async () => {
        await page.goto("/account/display-name", { waitUntil: "networkidle" });
        await expectAskedToLogIn(page);
        await logIn(page, account);
        await expect(heading(page)).toHaveText(english.change_display_name_title);
        await expectAddress(page, { path: "/account/display-name" });
      });

      await test.step("the form, filled in with the current name", async () => {
        const response = await openChange(page);
        expect(response.headers()["cache-control"]).toContain("no-store");
        await expect(page).toHaveTitle(pageTitle(english.change_display_name_title));
        await expect(shown(page, english.change_display_name_text)).toBeVisible();
        const field = nameInput(page);
        await expect(field).toHaveValue(account.displayName);
        await expect(field).toHaveJSProperty("type", "text");
        await expect(field).toHaveAttribute("name", "displayName");
        await expect(field).toHaveAttribute("autocomplete", "nickname");
        await expect(field).not.toHaveAttribute("maxlength");
        await expect(field).toHaveAccessibleDescription(english.sign_up_display_name_hint);
        await expect(submitButton(page)).toBeVisible();
        await expect(link(page, english.delete_account_back)).toHaveAttribute("href", /\/account$/);
      });

      const short = english.error_field_display_name_too_short;
      const characters = english.error_field_display_name_invalid_characters;
      for (const [name, typed, ...messages] of [
        ["US3-AS3 empty", "", english.error_field_required],
        ["US3-AS3 too short", "ab", short],
        ["US3-AS3 too long", "x".repeat(21), english.error_field_display_name_too_long],
        ["US3-AS3 two hyphens beside each other", "ab--cd", characters],
        ["US3-AS3 two rules", "_é", short, characters],
      ]) {
        await test.step(name, async () => {
          await openChange(page);
          await nameInput(page).fill(typed);
          await submitButton(page).click();
          await expectFieldError(page, typed, ...messages);
        });
      }

      for (const [name, typed] of [
        ["US3-AS2 the name of another player in other case", another.displayName.toLowerCase()],
        ["US3-AS2 a reserved name", reserved],
      ]) {
        await test.step(name, async () => {
          await openChange(page);
          await send(page, typed);
          await expectFieldError(page, typed, english.error_field_taken);
        });
      }

      await test.step("nothing was changed", async () => {
        await open(page, "/account", english.account_title);
        await expectAccountPage(page, account);
      });

      // Without JavaScript, the current name cannot be loaded then either, and the form stays.
      await test.step("the API cannot be reached", async () => {
        await openChange(page);
        await cutOffApi(page);
        const typed = newName();
        await send(page, typed);
        await expect(shown(page, english.change_display_name_failed)).toBeVisible();
        await expectRefused(page, typed);
        await page.unrouteAll({ behavior: "wait" });
      });

      await test.step("a session that ended while the form was open", async () => {
        await openChange(page);
        await nameInput(page).fill(newName());
        await endSession(context);
        await submitButton(page).click();
        await expectAskedToLogIn(page);
        await logIn(page, account);
        await expect(heading(page)).toHaveText(english.change_display_name_title);
        await expect(nameInput(page), "nothing was changed").toHaveValue(account.displayName);
      });
    });
  });
}

// ---------------------------------------------------------------------------------------------
// The limit (FR-011)

test("FR-011 after 10 submitted names in an hour, also refused ones, the page says when to try again and keeps the typed name", async ({
  page,
  context,
  browser,
  baseURL,
}) => {
  const account = await createAccount(browser);
  await logInToAccount(page, account);
  await openChange(page);
  expect(await useUpNameChanges(page, baseURL!), "names that the limit let through").toBe(10);

  const overTheLimit = async (one: Page) => {
    await openChange(one);
    const typed = newName();
    await send(one, typed);
    const message = main(one).getByText(tooManyMessage("en"));
    await expect(message).toBeVisible();
    const minutes = Number((await message.innerText()).match(/\d+/)![0]);
    expect(minutes, "minutes to wait, of at most an hour").toBeLessThanOrEqual(60);
    await expectRefused(one, typed);
  };

  await test.step("with JavaScript", () => overTheLimit(page));
  await test.step("without JavaScript", async () => {
    const plain = await browser.newContext({
      javaScriptEnabled: false,
      storageState: await context.storageState(),
      extraHTTPHeaders: connectionHeaders(),
    });
    await overTheLimit(await plain.newPage());
    await plain.close();
  });

  await open(page, "/account", english.account_title);
  await expectAccountPage(page, account);
});

// ---------------------------------------------------------------------------------------------
// Another website (FR-001, SC-003)

test("US3-AS1 a name change sent from another website is refused and changes nothing", async ({
  page,
  browser,
}) => {
  const account = await createAccount(browser);
  await logInToAccount(page, account);
  // The page is opened first: the app refuses such a form also for a page that does not exist.
  await openChange(page);
  const next = newName();
  await nameInput(page).fill(next);
  const form = await formOf(page);
  expect(form.fields.map(([, one]) => one)).toContain(next);

  expect(await sendFromOtherWebsite(page, form), "from a form of another website").toBe(403);
  // The same, with the session cookie surely sent along.
  const response = await page.request.post(form.action, {
    form: Object.fromEntries(form.fields),
    headers: { origin: "http://another-website.test", accept: "text/html" },
    maxRedirects: 0,
  });
  expect(response.status(), "with the cookie").toBe(403);
  await open(page, "/account", english.account_title);
  await expectAccountPage(page, account);

  // Our own page sends the same form with success, so only its origin was the reason.
  await openChange(page);
  await send(page, next);
  await expectSaved(page, next);
});

// ---------------------------------------------------------------------------------------------
// Sending and a lost answer, with JavaScript

test("US3-AS1 while saving, the form is not sent twice; after a lost answer, trying again works", async ({
  page,
  browser,
}) => {
  const account = await createAccount(browser);
  await logInToAccount(page, account);

  await test.step("sending", async () => {
    await openChange(page);
    const next = newName();
    await nameInput(page).fill(next);
    const network = await holdForms(page);
    try {
      await nameInput(page).press("Enter");
      const busy = button(page, english.reset_password_busy);
      await expect(busy).toHaveAttribute("aria-disabled", "true");
      await expect(busy).not.toHaveAttribute("disabled");
      await expect(announcement(page)).toHaveText(english.reset_password_busy);
      await expect(nameInput(page)).toHaveAttribute("readonly");
      await nameInput(page).press("Enter");
      await busy.click({ force: true });
    } finally {
      network.release();
    }
    await expectSaved(page, next);
    expect(network.sent, "forms that were sent").toHaveLength(1);
    await page.unrouteAll({ behavior: "wait" });
  });

  await test.step("only the answer is lost", async () => {
    await openChange(page);
    const next = newName();
    const sent = sentForms(page);
    // The name changes, but the answer never arrives.
    await page.route("**/account/display-name**", async (route) => {
      if (route.request().method() !== "POST") return route.fallback();
      await route.fetch({ maxRedirects: 0 });
      await route.abort("connectionreset");
    });
    await nameInput(page).fill(next);
    await submitButton(page).click();
    await expect(shown(page, english.change_display_name_failed)).toBeVisible();
    await expectRefused(page, next);
    await page.unrouteAll({ behavior: "wait" });

    await submitButton(page).click();
    await expectSaved(page, next);
    expect(sent).toHaveLength(2);
  });
});

// ---------------------------------------------------------------------------------------------
// SC-004 and FR-013: every state, with axe, on a small screen and in the test language

type Check = (state: string) => Promise<void>;

/** An account with an address too long for one line and the longest name there can be. */
function longDetails(): Details {
  const email = `a-very-long-name-of-a-player-${crypto.randomUUID()}@a-long-domain-name.test.example`;
  return { ...newDetails(email), displayName: `P${randomHex().slice(0, 19)}` };
}

async function nameStates(
  page: Page,
  w: Words,
  check: Check,
  account: Details,
  taken: string,
  baseURL: string,
  language: string,
): Promise<void> {
  const atField = (message: string) => expect(main(page).getByText(message).first()).toBeVisible();

  await open(page, "/log-in", w.log_in_title);
  await logIn(page, account, { w });
  await expectAccountPage(page, account, w);
  await expect(nameLink(page, w)).toBeVisible();
  await check("account, with the link");

  await openChange(page, w);
  await expect(nameInput(page, w)).toHaveValue(account.displayName);
  await check("name, the form");
  await page.setViewportSize({ width: 320, height: 640 });
  expect(
    await nameInput(page, w).evaluate((field) => field.scrollWidth - field.clientWidth),
    "pixels of a name of 20 characters that the field does not show at 320 px",
  ).toBeLessThanOrEqual(0);
  await page.setViewportSize({ width: 1280, height: 720 });

  await nameInput(page, w).fill("_é");
  await submitButton(page, w).click();
  await atField(w.error_field_display_name_invalid_characters);
  await check("name, refused");

  await openChange(page, w);
  await send(page, taken, w);
  await atField(w.error_field_taken);
  await check("name, taken");

  await page.context().setOffline(true);
  await submitButton(page, w).click();
  await expect(shown(page, w.change_display_name_failed)).toBeVisible();
  await check("name, failed");
  await page.context().setOffline(false);

  await openChange(page, w);
  const network = await holdForms(page);
  try {
    await submitButton(page, w).click();
    await expect(button(page, w.reset_password_busy)).toBeVisible();
    await check("name, sending");
  } finally {
    network.release();
  }
  await expect(shown(page, w.account_display_name_changed)).toBeVisible();
  await page.unrouteAll({ behavior: "wait" });
  await check("account, name saved");

  // A failed logout takes the place of that message.
  await page.context().setOffline(true);
  await button(page, w.account_log_out).click();
  await expect(shown(page, w.account_log_out_failed)).toBeVisible();
  await expect(shown(page, w.account_display_name_changed)).toHaveCount(0);
  await page.context().setOffline(false);

  await openChange(page, w);
  await useUpNameChanges(page, baseURL);
  await send(page, account.displayName, w);
  await expect(main(page).getByText(tooManyMessage(language))).toBeVisible();
  await check("name, over the limit");
}

test("SC-004 display name: no accessibility errors in light and dark mode, and every state fits 320 pixels", async ({
  page,
  browser,
  baseURL,
}) => {
  test.setTimeout(120_000);
  const account = await createAccount(browser, longDetails());
  const taken = await signUpElsewhere(browser);
  await nameStates(
    page,
    english,
    (state) =>
      test.step(state, async () => {
        await expectAccessible(page);
        await expectFitsSmallScreen(page, state);
      }),
    account,
    taken,
    baseURL!,
    "en",
  );
});

test("FR-013 display name: every text is in the test language, also at 320 pixels", async ({
  page,
  context,
  browser,
  baseURL,
}) => {
  test.setTimeout(120_000);
  const account = await createAccount(browser, longDetails());
  const taken = await signUpElsewhere(browser);
  await chooseTestLanguage(context, baseURL!);
  await nameStates(
    page,
    inTestWords(),
    (state) =>
      test.step(state, async () => {
        // Settings and names stay as they are in every language.
        await expectTranslated(page, state, [
          productName(),
          supportEmail(),
          productDomain(),
          account.email,
          account.displayName,
          taken,
        ]);
        await expectFitsSmallScreen(page, state);
      }),
    account,
    taken,
    baseURL!,
    "en-XA",
  );
});

test("FR-013 the texts of the display name change are in the translation files", () => {
  const source = translations("en");
  const changed = translations("en-XA");
  for (const [key, one] of Object.entries(english)) {
    expect.soft(source[key], `${key} in en.json`).toBe(one);
    expect.soft(changed[key] ?? "", `${key} in en-XA.json`).toMatch(/[\u00C0-\u017F]/);
  }
});

// ---------------------------------------------------------------------------------------------
// Only the keyboard

test("SC-004 a player changes the display name with only the keyboard, in order, with the focus where it helps", async ({
  page,
  context,
  browser,
}) => {
  const account = await createAccount(browser);
  const taken = await signUpElsewhere(browser);
  await logInToAccount(page, account);
  // High enough that nothing scrolls between the two pictures of a control.
  await page.setViewportSize({ width: 1280, height: 1600 });
  const header: [string, ReturnType<typeof bannerLink>][] = [
    ["product name", bannerLink(page, productName())],
    ["account link", bannerLink(page, english.layout_account)],
  ];
  const field = nameInput(page);
  const submit = submitButton(page);
  const next = newName();
  const retype = async (name: string) => {
    await page.keyboard.press("ControlOrMeta+a");
    await page.keyboard.type(name);
  };

  await test.step("the account page", async () => {
    await open(page, "/account", english.account_title);
    await expectTabOrder(page, [
      ...header,
      ["link to change the name", nameLink(page)],
      ["link to change the password", link(page, english.account_password_link)],
      ["logout button", button(page, english.account_log_out)],
      ["delete link", link(page, english.account_delete_link)],
    ]);
    await open(page, "/account", english.account_title);
    await tabTo(page, nameLink(page));
    await page.keyboard.press("Enter");
    await expect(heading(page)).toHaveText(english.change_display_name_title);
  });

  await test.step("the order of the form", async () => {
    await openChange(page);
    await expectTabOrder(page, [
      ...header,
      ["name field", field],
      ["save button", submit],
      ["link back", link(page, english.delete_account_back)],
    ]);
    await page.keyboard.press("Tab");
    await expect(
      page.getByRole("contentinfo").locator("a:focus"),
      "Tab after the link back reaches the footer",
    ).toHaveCount(1);
  });

  await test.step("an empty name: the focus goes to the field, and its error is read", async () => {
    await openChange(page);
    await field.fill("");
    await submit.focus();
    await page.keyboard.press("Enter");
    await expect(field).toBeFocused();
    await expect(field).toHaveAttribute("aria-invalid", "true");
    await expect(field).toHaveAccessibleDescription(/Please fill this in\./);
  });

  await test.step("a taken name: the focus goes back to the field", async () => {
    await openChange(page);
    await field.fill(taken);
    await submit.focus();
    await page.keyboard.press("Enter");
    await expect(field).toBeFocused();
    await expect(field).toHaveAccessibleDescription(/This display name is already taken\./);
    await expect(field).toHaveValue(taken);
  });

  await test.step("a failure keeps the focus and is announced", async () => {
    await openChange(page);
    await context.setOffline(true);
    await submit.focus();
    await page.keyboard.press("Enter");
    await expect(announcement(page)).toContainText(english.change_display_name_failed);
    await expect(submit).toBeFocused();
    await context.setOffline(false);
  });

  await test.step("the change, which is announced on the account page", async () => {
    await openChange(page);
    await tabTo(page, field);
    await retype(next);
    await page.keyboard.press("Enter");
    await expectSaved(page, next);
    await expect(announcement(page)).toContainText(english.account_display_name_changed);
  });
});

// ---------------------------------------------------------------------------------------------
// The privacy policy (FR-012). Its version is tested with the deletion.

/** Whether one of the texts has all of these. */
const some = (texts: string[], ...patterns: RegExp[]) =>
  texts.some((one) => patterns.every((pattern) => pattern.test(one)));

/** "changes a display name", "changes a password or display name", "name changes" and the like. */
const nameChange = /chang\w*[^.]{0,60}display name|display name[^.]{0,40}chang|name chang/i;

const says = (fact: string, found: boolean) => expect.soft(found, fact).toBe(true);

test("FR-012 the privacy policy says that a name change is recorded without names and limited for each account", async ({
  page,
}) => {
  await open(page, "/privacy", "Privacy policy");
  const paragraphs = await main(page).locator("section p").allInnerTexts();
  const sentences = paragraphs.flatMap((one) => one.split(/(?<=\.)\s+/));

  says("a name change is among what is recorded", some(sentences, /we record/i, nameChange));
  says(
    "a record never contains a display name",
    some(sentences, /record/i, /\b(never|no|not)\b/i, /contain|include/i, /display name/i),
  );
  says(
    "name changes are counted for each account, to limit them",
    some(paragraphs, /count|limit/i, nameChange, /account/i, /hour/i),
  );
  says(
    "the account ID in that count stays in memory for up to an hour after a deletion",
    some(paragraphs, /\bID\b/, /memory/i, /hour/i, /delet/i),
  );
});
