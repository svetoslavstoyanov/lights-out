import { type BrowserContext, type Locator, type Page } from "@playwright/test";
import { expectNoAccessibilityViolations } from "./accessibility.ts";
import { main, productDomain } from "./accounts.ts";
import { expect } from "./connection.ts";
import { productName, supportEmail } from "./status.ts";

// The one check that every page gets: axe in both colour modes, a small screen, only the keyboard
// and the test language.

export const chooseTestLanguage = (context: BrowserContext, url: string) =>
  context.addCookies([{ name: "PARAGLIDE_LOCALE", value: "en-XA", url }]);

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

/** `notTranslated` are values that no language changes, such as settings or a player's name. */
export async function expectTranslated(
  page: Page,
  state: string,
  notTranslated: string[],
): Promise<void> {
  await expect(page.locator("html")).toHaveAttribute("lang", "en-XA");
  const english = (await textsOf(page))
    .map((one) => notTranslated.reduce((rest, value) => rest.replaceAll(value, ""), one))
    .filter((one) => /\p{L}/u.test(one) && !/[\u00C0-\u017F]/.test(one));
  expect(english, `English texts in the state "${state}"`).toEqual([]);
}

export async function expectAccessible(page: Page): Promise<void> {
  for (const colorScheme of ["light", "dark"] as const) {
    await page.emulateMedia({ colorScheme, reducedMotion: "reduce" });
    // A colour halfway through a change would be measured wrongly.
    await page.evaluate(() => Promise.all(document.getAnimations().map((one) => one.finished)));
    await expectNoAccessibilityViolations(page);
  }
  await page.emulateMedia({ colorScheme: "light", reducedMotion: null });
}

/** WCAG 2.2 AA "Reflow" and "Resize text": 320 pixels wide, with normal and with 200% text. */
export async function expectFitsSmallScreen(page: Page, state: string): Promise<void> {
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
          "header a, footer a, main :is(h1,h2,p,li,dt,dd,label,input,button,a)",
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

export const skipLink = (page: Page) => page.getByRole("link", { name: "Skip to content" });
export const bannerLink = (page: Page, name: string) =>
  page.getByRole("banner").getByRole("link", { name, exact: true });

/**
 * Tab reaches the skip link and then each control in turn, which then looks different, so that the
 * focus is seen. The pictures without focus are taken first, while the skip link covers nothing.
 */
export async function expectTabOrder(page: Page, controls: [string, Locator][]): Promise<void> {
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

export interface PageCheck {
  /** The controls after the header, in the order of Tab. Leave out for a page of plain text. */
  controls?: [string, Locator][];
  /** The button of a form: pressing it with empty fields shows the errors. */
  submit?: Locator;
  /** The page has account data or a link's token, so the browser must not store it. */
  notStored?: boolean;
  /** What the player typed or chose, which no language changes. */
  values?: string[];
  status?: number;
}

export async function checkPage(page: Page, path: string, check: PageCheck = {}): Promise<void> {
  const { controls, submit, notStored, values = [], status = 200 } = check;
  const name = new URL(path, "http://app").pathname;
  // High enough that nothing scrolls between the two pictures of a control.
  await page.setViewportSize({ width: 1280, height: 1600 });
  const response = (await page.goto(path, { waitUntil: "networkidle" }))!;
  expect(response.status()).toBe(status);
  if (notStored) expect(response.headers()["cache-control"]).toContain("no-store");
  await expect(page.getByRole("heading", { level: 1 })).toHaveCount(1);
  const look = async (state: string) => {
    await expectAccessible(page);
    await expectFitsSmallScreen(page, state);
  };

  await look(name);
  if (controls) {
    await expectTabOrder(page, [
      ["product name", bannerLink(page, productName())],
      ["account link", bannerLink(page, "Account")],
      ...controls,
    ]);
  }
  if (submit) {
    for (const input of await main(page).locator("input[type=text]").all()) await input.fill("");
    await submit.click();
    await expect(main(page).locator("[aria-invalid=true]").first()).toBeVisible();
    await look(`${name} with errors`);
  }

  await chooseTestLanguage(page.context(), response.url());
  await page.reload({ waitUntil: "networkidle" });
  await expectTranslated(page, name, [productName(), supportEmail(), productDomain(), ...values]);
  await expectFitsSmallScreen(page, `${name} in the test language`);
}
