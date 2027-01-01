import { type Page } from "@playwright/test";
import { expect, test } from "../support/connection.ts";
import {
  announcement,
  appVersion,
  expectState,
  openStatus,
  productName,
  refreshButton,
  shown,
  supportEmail,
} from "../support/status.ts";

// The base page and the error pages, with the texts of "Base page" in plan.md. Their
// accessibility and languages are checked in pages.spec.ts.
const english = {
  layout_skip: "Skip to content",
  layout_support: "Questions or problems?",
  layout_version: "Version {version}",
  layout_account: "Account",
  layout_terms: "Terms of use",
  layout_privacy: "Privacy policy",
  layout_licences: "Licences",
  error_page_title: "{title} - {productName}",
  error_page_not_found_title: "Page not found",
  error_not_found: "We could not find what you are looking for.",
  error_page_unexpected_title: "This page cannot be shown",
  error_internal_error: "Something went wrong on our side. Please try again in a moment.",
  error_page_reference: "If you write to us, please add this reference:",
  error_page_connection_title: "No connection",
  error_page_connection_text:
    "We cannot be reached right now. Please check your internet connection and try again.",
  error_page_home: "Go to the start page",
  error_page_retry: "Try again",
  error_page_retrying: "Trying again…",
};

const unknownPath = "/this-page-does-not-exist";
const paths = ["/", "/status", unknownPath];

// ---------------------------------------------------------------------------------------------
// What a visitor finds

const heading = (page: Page) => page.getByRole("heading", { level: 1 });
const headerLinks = (page: Page) => page.getByRole("banner").getByRole("link");
/** The product name, which leads to the start page. */
const headerLink = (page: Page) =>
  page.getByRole("banner").getByRole("link", { name: productName(), exact: true });
const accountLink = (page: Page) =>
  page.getByRole("banner").getByRole("link", { name: english.layout_account, exact: true });
const footerLink = (page: Page, name: string) =>
  page.getByRole("contentinfo").getByRole("link", { name, exact: true });
const supportLink = (page: Page) =>
  page.getByRole("contentinfo").getByRole("link", { name: supportEmail(), exact: true });
const homeLink = (page: Page) =>
  page.getByRole("main").getByRole("link", { name: english.error_page_home });
const retryButton = (page: Page) =>
  page.getByRole("main").getByRole("button", { name: english.error_page_retry });
/** The only button of an error page, whatever its name is at the moment. */
const mainButton = (page: Page) => page.getByRole("main").getByRole("button");
const traceId = (page: Page) => page.getByRole("main").getByText(/^[0-9a-f]{32}$/);

async function open(page: Page, path: string): Promise<void> {
  const response = await page.goto(path, { waitUntil: "networkidle" });
  expect(response?.status(), `status of ${path}`).toBe(path === unknownPath ? 404 : 200);
  await page.evaluate(() => document.fonts.ready);
}

/**
 * The text of the page without the reference. That is random, so it may hold the digits of a status
 * by chance. Hidden text counts too, but not the content of scripts and styles.
 */
async function textWithoutReference(page: Page): Promise<string> {
  const reference = await traceId(page).innerText();
  const text = await page.locator("body").evaluate((body) => {
    const copy = body.cloneNode(true) as HTMLElement;
    for (const code of copy.querySelectorAll("script, style, noscript")) code.remove();
    return copy.textContent!;
  });
  return text.replaceAll(reference, "").replace(/\s+/g, " ");
}

/**
 * A real error of the web server that is not an unknown page, without any code made for tests: the
 * browser sends a form to a page that takes none.
 */
async function openUnexpectedError(page: Page): Promise<void> {
  await openStatus(page);
  const [response] = await Promise.all([
    page.waitForNavigation({ waitUntil: "networkidle" }),
    page.evaluate(() => {
      const form = document.body.appendChild(document.createElement("form"));
      form.method = "post";
      form.action = "/status";
      form.submit();
    }),
  ]);
  expect(response?.status()).toBe(405);
  await page.evaluate(() => document.fonts.ready);
}

/** Opens the status page, loses the connection and asks for a refresh with the keyboard. */
async function loseConnection(page: Page): Promise<void> {
  await refreshButton(page).focus();
  await page.context().setOffline(true);
  await page.keyboard.press("Enter");
}

/**
 * Takes over the requests for data, and leaves those for scripts, styles and fonts alone. Each one
 * waits for `release` and then ends as `answer` says.
 */
async function failDataRequests(page: Page) {
  const { promise: gate, resolve: release } = Promise.withResolvers<void>();
  const asked: string[] = [];
  await page.route("**/*", async (route) => {
    if (!["fetch", "xhr"].includes(route.request().resourceType())) return route.fallback();
    asked.push(route.request().url());
    await gate;
    return route.abort("internetdisconnected");
  });
  return { asked, release };
}

for (const path of paths) {
  test(`US6-AS2 ${path} has the base page: landmarks, header, footer and a browser icon`, async ({
    page,
    request,
  }) => {
    const errors: string[] = [];
    page.on("console", (message) => {
      // Chrome reports the 404 of the unknown page itself. That one is expected.
      const expected = path === unknownPath && message.location().url.endsWith(unknownPath);
      if (message.type() === "error" && !expected) errors.push(message.text());
    });
    page.on("pageerror", (error) => errors.push(error.message));
    await open(page, path);

    await expect(page).toHaveTitle(/\S/);
    if (path === "/status") await expect(page).toHaveTitle(`Status - ${productName()}`);
    if (path === unknownPath) {
      await expect(page).toHaveTitle(`${english.error_page_not_found_title} - ${productName()}`);
    }

    await expect(page.getByRole("banner")).toHaveCount(1);
    await expect(page.getByRole("contentinfo")).toHaveCount(1);
    await expect(page.getByRole("main")).toHaveCount(1);
    await expect(page.getByRole("main")).toHaveAttribute("id", /\S/);
    await expect(page.getByRole("main")).toHaveAttribute("tabindex", "-1");
    await expect(heading(page)).toHaveCount(1);
    await expect(page.getByRole("main").getByRole("heading", { level: 1 })).toHaveCount(1);
    await expect(announcement(page)).toHaveCount(1);
    await expect(announcement(page)).toHaveText("");

    await expect(headerLinks(page)).toHaveText([productName(), english.layout_account]);
    await expect(headerLink(page)).toHaveAttribute("href", "/");
    await expect(accountLink(page)).toHaveAttribute("href", /^(\.\/|\/)?account$/);
    await expect(page.getByRole("banner").getByRole("img")).toHaveCount(0);
    await expect(page.getByRole("banner").getByRole("heading")).toHaveCount(0);

    const footer = page.getByRole("contentinfo");
    await expect(footer.getByText(english.layout_support, { exact: true })).toBeVisible();
    await expect(supportLink(page)).toHaveAttribute("href", `mailto:${supportEmail()}`);
    await expect(footer.getByRole("link")).toHaveText([
      supportEmail(),
      english.layout_terms,
      english.layout_privacy,
      english.layout_licences,
    ]);
    for (const [name, target] of [
      [english.layout_terms, /^(\.\/|\/)?terms$/],
      [english.layout_privacy, /^(\.\/|\/)?privacy$/],
      [english.layout_licences, /licences\/third-party\.txt$/],
    ] as const) {
      await expect(footerLink(page, name)).toHaveAttribute("href", target);
    }
    await expect(footer.getByText(`Version ${appVersion()}`, { exact: true })).toBeVisible();
    // A short page still ends at the bottom of the window.
    const box = (await footer.boundingBox())!;
    expect(box.y + box.height, "bottom of the footer").toBeGreaterThanOrEqual(
      page.viewportSize()!.height - 1,
    );

    const icon = page.locator('head link[rel~="icon"]');
    await expect(icon).toHaveCount(1);
    const served = await request.get(new URL((await icon.getAttribute("href"))!, page.url()).href);
    expect(served.status(), "the browser icon").toBe(200);
    expect(served.headers()["content-type"]).toContain("image/svg+xml");
    expect(await served.text()).toContain("<svg");

    expect(errors, "errors in the console").toEqual([]);
  });
}

test("US6-AS2 an unknown address shows our page with status 404 and leads to the start page", async ({
  page,
}) => {
  await open(page, unknownPath);
  await expect(heading(page)).toHaveText(english.error_page_not_found_title);
  await expect(shown(page, english.error_not_found)).toBeVisible();
  await expect(page.locator("body")).not.toContainText(/Not Found|404/);
  await expect(mainButton(page)).toHaveCount(0);
  // Focus is not moved when an error page is the first page that loads.
  await expect(page.locator("body")).toBeFocused();

  await homeLink(page).click();
  await expect(page).toHaveURL(/\/$/);
  await expect(heading(page)).not.toHaveText(english.error_page_not_found_title);
});

test("US6-AS2 an unexpected error shows our page with a reference and no internal text", async ({
  page,
}) => {
  await openUnexpectedError(page);

  await expect(page).toHaveTitle(`${english.error_page_unexpected_title} - ${productName()}`);
  await expect(heading(page)).toHaveText(english.error_page_unexpected_title);
  await expect(shown(page, english.error_internal_error)).toBeVisible();
  await expect(shown(page, english.error_page_reference)).toBeVisible();
  await expect(traceId(page)).toBeVisible();
  await expect(retryButton(page)).toBeVisible();
  await expect(homeLink(page)).toHaveAttribute("href", "/");
  await expect(page.getByRole("contentinfo")).toBeVisible();
  expect(await textWithoutReference(page)).not.toMatch(
    /Method Not Allowed|Internal Error|form action|405/i,
  );
  await expect(page.locator("body")).toBeFocused();
});

test("US6-AS2 a lost connection during a refresh shows our page, and trying again recovers", async ({
  page,
}) => {
  await openStatus(page);
  await loseConnection(page);

  await expect(heading(page)).toHaveText(english.error_page_connection_title);
  await expect(page).toHaveTitle(`${english.error_page_connection_title} - ${productName()}`);
  await expect(shown(page, english.error_page_connection_text)).toBeVisible();
  await expect(retryButton(page)).toBeFocused();
  await expect(announcement(page)).toHaveCount(1);
  await expect(announcement(page)).toContainText(english.error_page_connection_title);
  await expect(announcement(page)).toContainText(english.error_page_connection_text);
  await expect(refreshButton(page)).toHaveCount(0);
  await expect(homeLink(page)).toHaveCount(0);
  await expect(page.getByText(english.error_page_reference)).toHaveCount(0);
  // The base page stays, with what it knows already.
  await expect(headerLink(page)).toHaveAccessibleName(productName());
  await expect(supportLink(page)).toBeVisible();
  await expect(page.getByRole("main")).toHaveCount(1);

  // Trying again on a slow network that still has no connection.
  await page.context().setOffline(false);
  const network = await failDataRequests(page);
  const width = (await mainButton(page).boundingBox())!.width;
  await page.keyboard.press("Enter");
  await expect(mainButton(page)).toHaveAccessibleName(english.error_page_retrying);
  await expect(mainButton(page)).toHaveAttribute("aria-disabled", "true");
  await expect(mainButton(page)).not.toHaveAttribute("disabled");
  await expect(mainButton(page)).toBeFocused();
  await expect(announcement(page)).toHaveText(english.error_page_retrying);
  expect((await mainButton(page).boundingBox())!.width, "width while busy").toBeCloseTo(width, 0);

  await expect.poll(() => network.asked.length).toBeGreaterThan(0);
  const asked = network.asked.length;
  await page.keyboard.press("Enter");
  await page.keyboard.press("Space");
  await page.waitForTimeout(300);
  expect(network.asked.length, "requests of the extra presses").toBe(asked);

  network.release();
  await expect(announcement(page)).toContainText(english.error_page_connection_title);
  await expect(announcement(page)).toContainText(english.error_page_connection_text);
  await expect(retryButton(page)).toBeFocused();
  await expect(heading(page)).toHaveText(english.error_page_connection_title);

  // And once more with the connection back.
  await page.unrouteAll({ behavior: "wait" });
  await page.keyboard.press("Enter");
  await expect(heading(page)).toHaveText(`${productName()} status`);
  await expect(heading(page)).toBeFocused();
  await expect(heading(page)).toHaveAttribute("tabindex", "-1");
  await expectState(page, "working");
});
