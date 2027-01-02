import { type APIResponse, type Page } from "@playwright/test";
import {
  askedToLogIn,
  button,
  createAccount,
  type Details,
  expectAccountPage,
  heading,
  link,
  logIn,
  logInToAccount,
  open,
  passwordField,
} from "../support/accounts.ts";
import { bannerLink } from "../support/checks.ts";
import { expect, test } from "../support/connection.ts";
import { openUnexpectedError } from "../support/errors.ts";
import { expectState, productName } from "../support/status.ts";

// User story 3 of specs/005-redesign: the header knows who is logged in. That asking does not keep
// a session alive (US3-AS5) is in the API tests, which can move the clock.

test.describe.configure({ timeout: 90_000 });
// A control that is missing fails the test soon, and not only at the end of its time.
test.use({ actionTimeout: 10_000 });

const unknownPath = "/this-page-does-not-exist";

const accountLink = (page: Page) => bannerLink(page, "Account");
const logInLink = (page: Page) => bannerLink(page, "Log in");
const footerLink = (page: Page, name: string) =>
  page.getByRole("contentinfo").getByRole("link", { name, exact: true });

type Shown = "Account" | "Log in" | "neither";

/** Waits until the header shows this link, and not the other. The product name is always there. */
async function expectHeader(page: Page, shown: Shown, where = ""): Promise<void> {
  await expect(
    page.getByRole("banner").getByRole("link"),
    `links of the header ${where}`,
  ).toHaveText(shown === "neither" ? [productName()] : [productName(), shown]);
}

/** As `expectHeader`, but without waiting: the link must be there together with the page. */
async function expectHeaderAtOnce(page: Page, shown: "Account" | "Log in"): Promise<void> {
  const texts = await page.getByRole("banner").getByRole("link").allInnerTexts();
  expect(
    texts.map((one) => one.trim().toLowerCase()),
    "links of the header when the page appears",
  ).toEqual([productName(), shown].map((one) => one.toLowerCase()));
}

/** Holds every check of the header back until `release`. `asked` counts them. */
async function holdChecks(page: Page, answer?: { loggedIn: boolean }) {
  const { promise: gate, resolve: release } = Promise.withResolvers<void>();
  const asked: string[] = [];
  await page.route(
    (url) => url.pathname === "/session",
    async (route) => {
      asked.push(route.request().url());
      await gate;
      await (answer ? route.fulfill({ json: answer }) : route.fallback());
    },
  );
  return { asked, release };
}

const waitForCheck = (asked: string[]) =>
  expect.poll(() => asked.length, { message: "checks of the header" }).toBeGreaterThan(0);

/** Marks the document, so that a test can tell that it moved between pages without loading one. */
const mark = (page: Page) => page.evaluate(() => Object.assign(window, { sameDocument: true }));
const isSameDocument = (page: Page) => page.evaluate(() => "sameDocument" in window);

let shared: Promise<Details> | undefined;

test("US3-AS1 US3-AS2 FR-011 FR-012 a visitor finds Log in on every page, and a logged-in player Account", async ({
  page,
  browser,
}) => {
  const account = await (shared ??= createAccount(browser));
  const paths = ["/", "/terms", "/log-in", "/status", unknownPath];
  for (const path of paths) {
    await page.goto(path, { waitUntil: "networkidle" });
    await expectHeader(page, "Log in", `of ${path}, logged out`);
  }
  await page.goto("/terms", { waitUntil: "networkidle" });
  await logInLink(page).click();
  await expect(page).toHaveURL("/log-in");

  await logIn(page, account);
  await expectAccountPage(page, account);
  await expectHeader(page, "Account", "of the account page");
  for (const path of paths) {
    await page.goto(path, { waitUntil: "networkidle" });
    await expectHeader(page, "Account", `of ${path}, logged in`);
  }
});

test("US3-AS2 FR-011 the header asks again between pages, so an ended session shows Log in", async ({
  page,
  context,
  browser,
}) => {
  const account = await (shared ??= createAccount(browser));
  await logInToAccount(page, account);
  await page.goto("/terms", { waitUntil: "networkidle" });
  await expectHeader(page, "Account");
  await mark(page);

  await context.clearCookies();
  await footerLink(page, "Privacy policy").click();

  await expect(page).toHaveURL("/privacy");
  await expectHeader(page, "Log in", "after moving to another page");
  expect(await isSameDocument(page), "the page was not loaded again").toBe(true);

  // Edge case: the session ends while a page with "Account" is open.
  await logInToAccount(page, account);
  await page.goto("/terms", { waitUntil: "networkidle" });
  await expectHeader(page, "Account");
  await context.clearCookies();
  await accountLink(page).click();
  await expect(page).toHaveURL(askedToLogIn);
  await expectHeader(page, "Log in", "after following an old Account link");
});

test("US3-AS3 FR-014 after logging in and logging out, the next page appears with the new link", async ({
  page,
  browser,
}) => {
  const account = await (shared ??= createAccount(browser));
  await open(page, "/log-in", "Log in");
  await expectHeader(page, "Log in");
  await mark(page);
  // No answer arrives from here on, so only the forms themselves can change the header.
  const checks = await holdChecks(page);

  await logIn(page, account);
  await expectAccountPage(page, account);
  await expectHeaderAtOnce(page, "Account");

  await button(page, "Log out").click();
  await expect(page).toHaveURL("/");
  await expect(heading(page)).toBeVisible();
  await expectHeaderAtOnce(page, "Log in");
  expect(await isSameDocument(page), "the page was not loaded again").toBe(true);
  checks.release();
});

test("US3-AS3 FR-014 after deleting the account, the next page appears with Log in", async ({
  page,
  browser,
}) => {
  const account = await createAccount(browser);
  await logInToAccount(page, account);
  await link(page, "Delete account").click();
  await expect(heading(page)).toHaveText("Delete your account");
  await expectHeader(page, "Account");
  const checks = await holdChecks(page);

  await passwordField(page).fill(account.password);
  await button(page, "Delete my account").click();

  await expect(heading(page)).toHaveText("Your account was deleted");
  await expectHeaderAtOnce(page, "Log in");
  checks.release();
});

test("US3-AS3 after a logout, the back button shows no private data and the header ends with Log in", async ({
  page,
  browser,
}) => {
  const account = await (shared ??= createAccount(browser));
  await logInToAccount(page, account);
  await button(page, "Log out").click();
  await expect(page).toHaveURL("/");

  await page.goBack({ waitUntil: "networkidle" });

  await expect(page).toHaveURL(askedToLogIn);
  await expect(page.locator("body")).not.toContainText(account.email);
  await expect(page.locator("body")).not.toContainText(account.displayName);
  await expectHeader(page, "Log in", "after going back");
});

test("US3-AS4 FR-014 while the check is slow, pages work, the first with neither link and later ones with the last", async ({
  page,
  browser,
}) => {
  const account = await (shared ??= createAccount(browser));
  await logInToAccount(page, account);
  const first = await holdChecks(page);
  await page.goto("/terms");
  await waitForCheck(first.asked);

  await expect(heading(page)).toHaveText("Terms of use");
  await expectHeader(page, "neither", "of the first page, before the answer");
  // A hidden link is not reached with the keyboard either.
  await bannerLink(page, productName()).focus();
  await page.keyboard.press("Tab");
  await expect(page.getByRole("banner").locator(":focus")).toHaveCount(0);
  await footerLink(page, "Privacy policy").click();
  await expect(heading(page)).toHaveText("Privacy policy");
  await expectHeader(page, "neither", "of the next page, before any answer");

  first.release();
  await expectHeader(page, "Account", "after the answer");

  await page.unrouteAll({ behavior: "wait" });
  const later = await holdChecks(page);
  await footerLink(page, "Terms of use").click();
  await expect(heading(page)).toHaveText("Terms of use");
  await waitForCheck(later.asked);
  await expectHeader(page, "Account", "between pages, before the new answer");
  later.release();
});

for (const { width, textSize } of [
  { width: 1280, textSize: 16 },
  { width: 320, textSize: 32 },
]) {
  test(`US3-AS4 FR-014 at ${width} px with ${textSize} px text, the link arrives without moving the page`, async ({
    page,
  }) => {
    await page.setViewportSize({ width, height: 720 });
    const session = await page.context().newCDPSession(page);
    await session.send("Page.enable");
    await session.send("Page.setFontSizes", {
      fontSizes: { standard: textSize, fixed: textSize },
    });
    const places = async () => {
      await page.evaluate(() => document.fonts.ready);
      const boxes = [];
      for (const part of [
        page.getByRole("banner"),
        bannerLink(page, productName()),
        page.getByRole("main"),
        heading(page),
        page.getByRole("contentinfo"),
      ]) {
        boxes.push(await part.boundingBox());
      }
      return boxes;
    };

    for (const path of ["/terms", "/log-in"]) {
      for (const loggedIn of [true, false]) {
        // The answer is made here, so that only the place of the link is looked at.
        const checks = await holdChecks(page, { loggedIn });
        await page.goto(path);
        await waitForCheck(checks.asked);
        await expect(page.locator("html")).toHaveCSS("font-size", `${textSize}px`);
        await expectHeader(page, "neither", `of ${path}, before the answer`);
        const before = await places();

        checks.release();
        const shown = loggedIn ? "Account" : "Log in";
        const arrived = bannerLink(page, shown);
        await expect(arrived).toBeVisible();

        expect(await places(), `places on ${path} when "${shown}" arrives`).toEqual(before);
        const box = (await arrived.boundingBox())!;
        expect(box.x, "left edge of the link").toBeGreaterThanOrEqual(0);
        expect(box.x + box.width, "right edge of the link").toBeLessThanOrEqual(width);
        await page.unrouteAll({ behavior: "wait" });
      }
    }
  });
}

for (const failure of ["an answer of 503", "no answer"]) {
  test(`US3-AS4 FR-014 with ${failure} to the check, there is neither link and no page fails`, async ({
    page,
  }) => {
    const crashes: string[] = [];
    page.on("pageerror", (error) => crashes.push(error.message));
    const asked: string[] = [];
    const breakChecks = () =>
      page.route(
        (url) => url.pathname === "/session",
        (route) => {
          asked.push(route.request().url());
          return failure === "no answer" ? route.abort("failed") : route.fulfill({ status: 503 });
        },
      );

    // First a check that works, so that a later failure has a link to take away.
    await page.goto("/terms", { waitUntil: "networkidle" });
    await expectHeader(page, "Log in");
    await breakChecks();
    await footerLink(page, "Privacy policy").click();
    await expect(heading(page)).toHaveText("Privacy policy");
    await waitForCheck(asked);
    await expectHeader(page, "neither", "after a failed check between pages");

    for (const [path, title] of [
      ["/", undefined],
      ["/status", `${productName()} status`],
      [unknownPath, "Page not found"],
    ] as const) {
      const before = asked.length;
      await page.goto(path, { waitUntil: "networkidle" });
      await expect.poll(() => asked.length, `checks of ${path}`).toBeGreaterThan(before);
      await expect(heading(page)).toHaveCount(1);
      if (title) await expect(heading(page)).toHaveText(title);
      if (path === "/status") await expectState(page, "working");
      await expectHeader(page, "neither", `of ${path}`);
    }
    expect(crashes, "errors of the page").toEqual([]);
  });
}

test("US3-AS2 FR-011 after Try again on the no-connection page, the wanted page has its link", async ({
  page,
  context,
}) => {
  await page.goto("/sign-up", { waitUntil: "networkidle" });
  await expectHeader(page, "Log in");

  await context.setOffline(true);
  await page.getByRole("main").getByRole("link", { name: "Log in", exact: true }).click();
  await expect(heading(page)).toHaveText("No connection");
  // The check failed too, so a link seen later comes from a new check.
  await expectHeader(page, "neither", "of the no-connection page");

  await context.setOffline(false);
  await button(page, "Try again").click();

  await expect(page).toHaveURL("/log-in");
  await expect(heading(page)).toHaveText("Log in");
  await expectHeader(page, "Log in", "of the page that Try again led to");
});

/** The answer of the web server to one check: it is never stored and sets no cookie. */
const expectAnswer = async (asked: Promise<APIResponse>, loggedIn: boolean, who: string) => {
  const response = await asked;
  expect(response.status(), who).toBe(200);
  expect(response.headers()["cache-control"], who).toContain("no-store");
  expect(response.headers()["set-cookie"], who).toBeUndefined();
  expect(await response.json(), who).toEqual({ loggedIn });
};

test("FR-011 FR-014 GET /session answers whether this visitor is logged in, and is never stored", async ({
  page,
  browser,
  request,
}) => {
  const unknownKey = { Cookie: `session=${"A".repeat(43)}` };

  await expectAnswer(request.get("/session"), false, "without a cookie");
  await expectAnswer(
    request.get("/session", { headers: unknownKey }),
    false,
    "with an unknown key",
  );

  await logInToAccount(page, await (shared ??= createAccount(browser)));
  await expectAnswer(page.request.get("/session"), true, "logged in");
  // One visitor's answer is never another's.
  await expectAnswer(request.get("/session"), false, "another visitor, after that");
});

test("US3-AS1 US3-AS2 the account pages, the account-deleted page and the error pages have the right link", async ({
  page,
  context,
  browser,
}) => {
  const account = await (shared ??= createAccount(browser));
  await logInToAccount(page, account);
  for (const path of [
    "/account/display-name",
    "/account/password",
    "/account/delete",
    "/account-deleted",
  ]) {
    await page.goto(path, { waitUntil: "networkidle" });
    await expect(page).toHaveURL(path);
    await expectHeader(page, "Account", `of ${path}, logged in`);
  }
  await openUnexpectedError(page);
  await expect(heading(page)).toHaveText("This page cannot be shown");
  await expectHeader(page, "Account", "of the unexpected error, logged in");

  await context.clearCookies();
  await page.goto("/account-deleted", { waitUntil: "networkidle" });
  await expectHeader(page, "Log in", "of the account-deleted page, logged out");
  await openUnexpectedError(page);
  await expectHeader(page, "Log in", "of the unexpected error, logged out");
});
