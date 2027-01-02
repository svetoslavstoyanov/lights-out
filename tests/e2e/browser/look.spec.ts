import { type Locator, type Page } from "@playwright/test";
import {
  button,
  emailField,
  heading,
  link,
  logIn,
  main,
  open,
  passwordField,
  text,
} from "../support/accounts.ts";
import {
  bannerLink,
  expectAccessible,
  expectFitsSmallScreen,
  skipLink,
} from "../support/checks.ts";
import { expect, test } from "../support/connection.ts";
import { loseConnection, openUnexpectedError, traceId } from "../support/errors.ts";
import { newEmail } from "../support/mail.ts";
import {
  expectMessageIcon,
  messages,
  offlineUrl,
  openStatus,
  productName,
  shown,
  stateIcons,
} from "../support/status.ts";

// The racing look of specs/005-redesign, as a visitor sees it. The shared check of every page is in
// pages.spec.ts, and the behaviour of the forms in the tests of their own features.

const tagline = "Practice. Qualify. Race.";
const required = "Please fill this in.";
const newConfirmation = "Get a new confirmation email";

/** The pages that have two parts on a wide screen (research.md, sections 5 and 7). */
const twoPartPages = [
  ["the log-in page", "/log-in"],
  ["the sign-up page", "/sign-up"],
  ["the page after signing up", "/sign-up/sent"],
  ["the confirmation page", "/confirm-email"],
  ["the page for a new link", "/confirm-email/new"],
  ["the forgot-password page", "/forgot-password"],
  ["the reset-password page", "/reset-password"],
];

// High enough that the header, the lights and the form are all on the screen.
const resize = (page: Page, width: number) => page.setViewportSize({ width, height: 1600 });

async function visit(page: Page, path: string): Promise<void> {
  await page.goto(path, { waitUntil: "networkidle" });
  await page.evaluate(() => document.fonts.ready);
}

// ---------------------------------------------------------------------------------------------
// What the eye sees

const picture = (target: Page | Locator) =>
  target.screenshot({ animations: "disabled", caret: "hide" });

/** Reads the pixels of a screenshot in an empty page, which no content security policy limits. */
async function readPixels(page: Page, screenshot: Buffer) {
  const empty = await page.context().newPage();
  try {
    return await empty.evaluate(async (data) => {
      const image = new Image();
      image.src = `data:image/png;base64,${data}`;
      await image.decode();
      const canvas = new OffscreenCanvas(image.width, image.height);
      const context = canvas.getContext("2d")!;
      context.drawImage(image, 0, 0);
      const pixels = context.getImageData(0, 0, image.width, image.height).data;

      let sum = 0;
      // The colour of the start lights, `start-light` in contracts/look.md. Nothing else has it.
      const red: { x: number; y: number }[] = [];
      for (let at = 0; at < pixels.length; at += 4) {
        const [r, g, b] = [pixels[at], pixels[at + 1], pixels[at + 2]];
        sum += 0.2126 * r + 0.7152 * g + 0.0722 * b;
        if (Math.abs(r - 232) <= 16 && Math.abs(g - 33) <= 16 && Math.abs(b - 46) <= 16) {
          const index = at / 4;
          red.push({ x: index % image.width, y: Math.floor(index / image.width) });
        }
      }
      return { brightness: sum / (pixels.length / 4), red };
    }, screenshot.toString("base64"));
  } finally {
    await empty.close();
  }
}

/** From 0, black, to 255, white. */
const brightness = async (page: Page, screenshot: Buffer) =>
  (await readPixels(page, screenshot)).brightness;
const dark = 70;

interface Box {
  left: number;
  top: number;
  right: number;
  bottom: number;
}

/** One box around each set of start lights on the screen. Lamps up to 48 px apart are one set. */
async function startLights(page: Page): Promise<Box[]> {
  const { red } = await readPixels(page, await picture(page));
  let sets: Box[] = [];
  const near = (a: Box, b: Box) =>
    a.left - b.right <= 48 &&
    b.left - a.right <= 48 &&
    a.top - b.bottom <= 48 &&
    b.top - a.bottom <= 48;
  for (const { x, y } of red) {
    let box: Box = { left: x, top: y, right: x, bottom: y };
    const joined = sets.filter((set) => near(set, box));
    for (const set of joined) {
      box = {
        left: Math.min(box.left, set.left),
        top: Math.min(box.top, set.top),
        right: Math.max(box.right, set.right),
        bottom: Math.max(box.bottom, set.bottom),
      };
    }
    sets = [...sets.filter((set) => !joined.includes(set)), box];
  }
  // A few single pixels are no lamp.
  return sets.filter((set) => set.right - set.left > 4 && set.bottom - set.top > 4);
}

/** The places of the matches that can be seen, which leaves out text for screen readers only. */
async function seen(matches: Locator) {
  const boxes = [];
  for (const match of await matches.all()) {
    const box = await match.evaluate((element) => {
      const { x, y, width, height } = element.getBoundingClientRect();
      const hit = document.elementFromPoint(x + width / 2, y + height / 2);
      return width > 1 && height > 1 && element.contains(hit) ? { x, y, width, height } : null;
    });
    if (box) boxes.push(box);
  }
  return boxes;
}

const taglines = (scope: Page | Locator) => scope.getByText(tagline, { exact: true });

/** The product name, the tagline and the lights are all in the header, and only there. */
async function expectInHeader(page: Page, state: string): Promise<void> {
  const banner = page.getByRole("banner");
  await expect
    .poll(async () => (await seen(taglines(page))).length, { message: `taglines, ${state}` })
    .toBe(1);
  expect(await seen(taglines(banner)), `tagline in the header, ${state}`).toHaveLength(1);
  const names = page.getByText(productName(), { exact: true });
  expect(await seen(names), `product names, ${state}`).toHaveLength(1);
  expect(await seen(bannerLink(page, productName())), `name in header, ${state}`).toHaveLength(1);

  const lights = await startLights(page);
  expect(lights, `sets of start lights, ${state}`).toHaveLength(1);
  const header = (await banner.boundingBox())!;
  expect(lights[0].bottom, `lights in the header, ${state}`).toBeLessThan(header.y + header.height);
}

/** The lights and the tagline are beside the content, and the header shows neither. */
async function expectTwoParts(page: Page, state: string): Promise<void> {
  await expect
    .poll(async () => (await seen(taglines(page))).length, { message: `taglines, ${state}` })
    .toBe(1);
  expect(await seen(taglines(page.getByRole("banner"))), `header tagline, ${state}`).toEqual([]);
  expect(await seen(bannerLink(page, productName())), `header name, ${state}`).toEqual([]);
  expect(
    await seen(page.getByText(productName(), { exact: true })),
    `product names, ${state}`,
  ).toHaveLength(1);

  const [line] = await seen(taglines(page));
  const title = (await heading(page).boundingBox())!;
  expect(line.x + line.width, `tagline left of the title, ${state}`).toBeLessThanOrEqual(title.x);
  expect(line.y + line.height, `tagline not above the content, ${state}`).toBeGreaterThan(title.y);

  const lights = await startLights(page);
  expect(lights, `sets of start lights, ${state}`).toHaveLength(1);
  expect(lights[0].right, `lights left of the title, ${state}`).toBeLessThanOrEqual(title.x);
}

// ---------------------------------------------------------------------------------------------
// US1-AS1: one dark look

for (const path of ["/", "/log-in", "/terms", "/status", "/this-page-does-not-exist"]) {
  test(`US1-AS1 a device in light mode gets the dark look of ${path}`, async ({ page }) => {
    await page.emulateMedia({ colorScheme: "light", reducedMotion: "reduce" });
    await visit(page, path);
    const inLightMode = await picture(page);

    expect(await brightness(page, inLightMode), "brightness of the page").toBeLessThan(dark);
    // What the browser draws itself, such as scroll bars, follows this.
    await expect(page.locator("html")).toHaveCSS("color-scheme", "dark");

    await page.emulateMedia({ colorScheme: "dark", reducedMotion: "reduce" });
    expect((await picture(page)).equals(inLightMode), "the same in dark mode").toBe(true);
  });
}

test("US1-AS1 a device in light mode sees no white page before the styles arrive", async ({
  page,
}) => {
  await page.emulateMedia({ colorScheme: "light" });
  await page.route("**/*", (route) =>
    route.request().resourceType() === "stylesheet" ? route.abort() : route.fallback(),
  );
  await page.goto("/log-in", { waitUntil: "networkidle" });

  // The edge left of the content, which shows only the page's background: without styles, pictures
  // are large and could cover the middle.
  const edge = await page.screenshot({ clip: { x: 0, y: 0, width: 6, height: 700 } });
  expect(await brightness(page, edge), "brightness of the background").toBeLessThan(dark);
});

test("US1-AS1 a field that the browser fills in is dark on a device in light mode", async ({
  page,
}) => {
  await page.emulateMedia({ colorScheme: "light", reducedMotion: "reduce" });
  await visit(page, "/log-in");

  // No test can make the browser fill in a saved password, so its developer tools set the state.
  const session = await page.context().newCDPSession(page);
  await session.send("DOM.enable");
  await session.send("CSS.enable");
  const { root } = await session.send("DOM.getDocument");
  const { nodeIds } = await session.send("DOM.querySelectorAll", {
    nodeId: root.nodeId,
    selector: "main input:is([type=email], [type=password])",
  });
  expect(nodeIds).toHaveLength(2);
  for (const nodeId of nodeIds) {
    await session.send("CSS.forcePseudoState", { nodeId, forcedPseudoClasses: ["autofill"] });
  }

  for (const field of [emailField(page), passwordField(page)]) {
    await expect
      .poll(async () => brightness(page, await picture(field)), {
        message: "brightness of a filled-in field",
      })
      .toBeLessThan(dark);
  }
});

// ---------------------------------------------------------------------------------------------
// US1-AS2 and AS3: two parts, and the header

for (const [name, path] of twoPartPages) {
  test(`US1-AS2 ${name} has two parts from 1024 px and one column below`, async ({ page }) => {
    await resize(page, 1280);
    await visit(page, path);
    for (const width of [1280, 1024]) {
      await resize(page, width);
      await expectTwoParts(page, `${width} px`);
    }

    for (const width of [1023, 390]) {
      await resize(page, width);
      await expectInHeader(page, `${width} px`);
      const [line] = await seen(taglines(page));
      const title = (await heading(page).boundingBox())!;
      expect(line.y + line.height, `one column, ${width} px`).toBeLessThanOrEqual(title.y);
    }
  });
}

test("US1-AS3 the header has lights, product name and tagline once on every width", async ({
  page,
}) => {
  await visit(page, "/terms");
  for (const width of [320, 390, 1023, 1024, 1280]) {
    await resize(page, width);
    await expectInHeader(page, `/terms at ${width} px`);
  }

  await visit(page, "/log-in");
  await resize(page, 320);
  await expectInHeader(page, "/log-in at 320 px");
});

test("US1-AS3 on a wide page with two parts, the header's product name shows while it has the focus", async ({
  page,
}) => {
  await resize(page, 1280);
  await visit(page, "/log-in");
  const name = bannerLink(page, productName());
  await expect(name).toHaveCount(1);
  expect(await seen(name), "without the focus").toEqual([]);

  await page.keyboard.press("Tab");
  await expect(skipLink(page)).toBeFocused();
  await page.keyboard.press("Tab");
  await expect(name).toBeFocused();
  expect(await seen(name), "with the focus").toHaveLength(1);
});

// ---------------------------------------------------------------------------------------------
// US1-AS4: errors

/** An error has bold, underlined text, and a hidden icon centred on its first line. */
async function expectErrorLook(error: Locator): Promise<void> {
  await expect(error).toBeVisible();
  const look = await error.evaluate((element) => {
    let underlined = false;
    for (let node: Element | null = element; node; node = node.parentElement) {
      underlined ||= getComputedStyle(node).textDecorationLine.includes("underline");
    }
    const range = document.createRange();
    range.selectNodeContents(element);
    const line = range.getClientRects()[0];
    const middle = line.top + line.height / 2;
    const icons = [...document.querySelectorAll("main :is(svg, img, [aria-hidden=true])")]
      .map((icon) => ({ icon, box: icon.getBoundingClientRect() }))
      .filter(
        ({ box }) =>
          box.width >= 12 &&
          box.right <= line.left + 1 &&
          box.right > line.left - 40 &&
          box.top < line.bottom &&
          box.bottom > line.top,
      );
    return {
      weight: Number(getComputedStyle(element).fontWeight),
      underlined,
      hidden: icons.map(({ icon }) => !!icon.closest("[aria-hidden=true]")),
      offCentre: icons.map(({ box }) => Math.abs(box.top + box.height / 2 - middle)),
    };
  });
  expect(look.weight, "bold text").toBeGreaterThanOrEqual(700);
  expect(look.underlined, "underlined text").toBe(true);
  expect(look.hidden.length, "an icon before the text").toBeGreaterThan(0);
  expect(look.hidden, "the icon is hidden from screen readers").not.toContain(false);
  expect(Math.max(...look.offCentre), "the icon is level with the first line").toBeLessThan(4);
}

test("US1-AS4 the error of a field has an icon and bold, underlined text", async ({ page }) => {
  await open(page, "/log-in", text.logInTitle);
  await button(page, text.logIn).click();

  await expect(emailField(page)).toHaveAccessibleDescription(required);
  await expectErrorLook(main(page).getByText(required, { exact: true }).first());
});

const colour = (of: Locator) => of.evaluate((element) => getComputedStyle(element).color);

test("US1-AS4 a link inside the error of a form has the colour of normal text", async ({
  page,
}) => {
  await open(page, "/log-in", text.logInTitle);
  await logIn(page, { email: newEmail(), password: `pw-${crypto.randomUUID()}` });
  const error = shown(page, text.wrongDetails);
  await expectErrorLook(error);

  const inside = link(page, newConfirmation);
  const normal = await colour(page.locator("body"));
  await page.mouse.move(0, 0);
  expect(await colour(inside), "colour of the link").toBe(normal);
  expect(await colour(error), "colour of the error's own text").not.toBe(normal);
  await expect(inside).toHaveCSS("text-decoration-line", "underline");
});

// ---------------------------------------------------------------------------------------------
// FR-004: decoration

for (const [path, width] of [
  ["/log-in", 1280],
  ["/terms", 390],
] as const) {
  test(`FR-004 the start lights of ${path} are hidden from screen readers and nothing moves`, async ({
    page,
  }) => {
    await page.emulateMedia({ reducedMotion: "no-preference" });
    await resize(page, width);
    await visit(page, path);

    const { red } = await readPixels(page, await picture(page));
    expect(red.length, "pixels of the start lights").toBeGreaterThan(50);
    const readAloud = await page.evaluate(
      (points) =>
        points
          .map(({ x, y }) => document.elementFromPoint(x, y)!)
          .filter((element) => !element.closest("[aria-hidden=true]"))
          .map((element) => element.outerHTML.slice(0, 80)),
      // The middle of a lamp, not its soft edge.
      red.filter((_, index) => index % 25 === Math.floor(25 / 2)),
    );
    expect([...new Set(readAloud)], "lights that screen readers may read").toEqual([]);

    const moving = await page.evaluate(
      () =>
        document.getAnimations().length +
        document.querySelectorAll("animate, animateMotion, animateTransform").length,
    );
    expect(moving, "animations").toBe(0);
  });
}

// ---------------------------------------------------------------------------------------------
// US2-AS3: the states of the status page. "Database does not answer" is in the outage tests.

test("US2-AS3 a service that does not answer is told by icons and words, not only by colour", async ({
  page,
}) => {
  await openStatus(page);
  const [working] = await stateIcons(page);

  await openStatus(page, offlineUrl());
  await expectMessageIcon(page, messages.unavailable.title);
  const [unavailable, unknown] = await stateIcons(page);
  expect(new Set([working, unavailable, unknown]).size, "each state has its own icon").toBe(3);
});

// ---------------------------------------------------------------------------------------------
// US2-AS4 and SC-002: error pages. Their texts and buttons are in us6-base-page.spec.ts.

test("US2-AS4 the reference of an unexpected error can be selected and copied", async ({
  page,
  context,
}) => {
  await context.grantPermissions(["clipboard-read", "clipboard-write"]);
  await openUnexpectedError(page);
  const reference = (await traceId(page).innerText()).trim();

  await traceId(page).click({ clickCount: 3 });
  await page.keyboard.press("ControlOrMeta+c");
  const copied = await page.evaluate(() => navigator.clipboard.readText());
  expect(copied.trim()).toBe(reference);
});

test("SC-002 US2-AS4 the unexpected error page is accessible and fits a small screen", async ({
  page,
}) => {
  await openUnexpectedError(page);
  await expect(traceId(page)).toBeVisible();

  await expectAccessible(page);
  await expectFitsSmallScreen(page, "unexpected error");
});

test("SC-002 US2-AS4 the page for no connection is accessible and fits a small screen", async ({
  page,
}) => {
  await openStatus(page);
  await loseConnection(page);
  await expect(heading(page)).toHaveText("No connection");

  await expectAccessible(page);
  await expectFitsSmallScreen(page, "no connection");
});

/** The pictures in the content that are no part of a button or a link, which have their own. */
const pageIcons = (page: Page) =>
  main(page).locator("svg:not(:is(a, button) *), img:not(:is(a, button) *)");

const errorPages: [string, string, (page: Page) => Promise<void>][] = [
  ["the unknown address", "Page not found", (page) => visit(page, "/this-page-does-not-exist")],
  ["the unexpected error", "This page cannot be shown", openUnexpectedError],
  [
    "no connection",
    "No connection",
    async (page) => {
      await openStatus(page);
      await loseConnection(page);
    },
  ],
];

for (const [name, title, openError] of errorPages) {
  test(`FR-003 US2-AS4 ${name} shows an icon, hidden from screen readers, with its words`, async ({
    page,
  }) => {
    await openError(page);
    await expect(heading(page)).toHaveText(title);

    const icon = pageIcons(page).first();
    await expect(icon, "an icon on the error page").toBeVisible();
    const box = (await icon.boundingBox())!;
    expect(Math.min(box.width, box.height), "size of the icon").toBeGreaterThanOrEqual(12);
    // With the words: beside them or above them, not somewhere below.
    const words = (await heading(page).boundingBox())!;
    expect(box.y, "the icon is not below the title").toBeLessThan(words.y + words.height);
    const readAloud = await pageIcons(page).evaluateAll(
      (icons) =>
        icons.filter(
          (element) => !element.closest("[aria-hidden=true]") && element.getAttribute("alt") !== "",
        ).length,
    );
    expect(readAloud, "icons that screen readers may read").toBe(0);
  });
}

/**
 * The plain page that is shown when not even the layout can be. No visitor can ask for it: the
 * header is the one with which the web server asks itself, so that it does not try again without end.
 */
async function openPlainError(page: Page): Promise<void> {
  await page.route(`**${plainErrorPath}`, (route) =>
    route.continue({ headers: { ...route.request().headers(), "x-sveltekit-error": "true" } }),
  );
  const response = await page.goto(plainErrorPath, { waitUntil: "networkidle" });
  expect(response?.status()).toBe(404);
  // It is the plain page: the normal error page has the header and the footer.
  await expect(page.getByRole("contentinfo")).toHaveCount(0);
}
const plainErrorPath = "/this-page-does-not-exist";

test("SC-002 the plain error page is accessible, fits a small screen and loads nothing", async ({
  page,
}) => {
  const requests: string[] = [];
  page.on("request", (request) => requests.push(new URL(request.url()).pathname));
  await openPlainError(page);

  await expect(page.getByText("Something went wrong")).toBeVisible();
  await expect(page.getByText("404", { exact: true })).toBeVisible();
  await expectAccessible(page);
  await expectFitsSmallScreen(page, "plain error page");
  expect(requests, "only the page itself is loaded").toEqual([plainErrorPath]);
});

test("FR-002 US2-AS4 a device in light mode gets the dark look of the plain error page", async ({
  page,
}) => {
  await page.emulateMedia({ colorScheme: "light" });
  await openPlainError(page);

  const inLightMode = await picture(page);
  expect(await brightness(page, inLightMode), "brightness of the page").toBeLessThan(dark);
  await expect(page.locator("html")).toHaveCSS("color-scheme", "dark");
  await page.emulateMedia({ colorScheme: "dark" });
  expect((await picture(page)).equals(inLightMode), "the same in dark mode").toBe(true);
});

// ---------------------------------------------------------------------------------------------
// FR-006: the tab icon, "logo mark A" on the board of the components: today's mark in orange

test("FR-006 the tab icon is the mark with four lights in the new orange", async ({
  page,
  request,
}) => {
  await page.goto("/");
  const href = (await page.locator('head link[rel~="icon"]').getAttribute("href"))!;
  const served = await request.get(new URL(href, page.url()).href);
  expect(served.status()).toBe(200);

  const icon = await page.context().newPage();
  const look = await icon.evaluate(
    async (svg) => {
      const image = new Image();
      image.src = `data:image/svg+xml;charset=utf-8,${encodeURIComponent(svg)}`;
      await image.decode();
      const size = 64;
      const context = new OffscreenCanvas(size, size).getContext("2d")!;
      context.drawImage(image, 0, 0, size, size);
      /** `x` and `y` from 0 to 1. The orange is `primary` in contracts/look.md. */
      const colourAt = (x: number, y: number) => {
        const [r, g, b, a] = context.getImageData(x * size, y * size, 1, 1).data;
        if (a < 250) return "none";
        if (Math.abs(r - 255) <= 8 && Math.abs(g - 90) <= 8 && Math.abs(b - 54) <= 8)
          return "orange";
        return Math.max(r, g, b) < 70 ? "dark" : `rgb(${r}, ${g}, ${b})`;
      };
      // The top right light is out: a ring, so some of its quarter is dark.
      let darkAroundTopRight = false;
      for (let x = 0.55; x < 0.9; x += 1 / size) {
        darkAroundTopRight ||= colourAt(x, 0.28) === "dark";
      }
      return {
        background: [colourAt(0.5, 0.1), colourAt(0.5, 0.5), colourAt(0.1, 0.5)],
        topLeft: colourAt(0.28, 0.28),
        bottomLeft: colourAt(0.28, 0.72),
        bottomRight: colourAt(0.72, 0.72),
        topRight: colourAt(0.72, 0.28),
        darkAroundTopRight,
      };
    },
    await served.text(),
  );
  await icon.close();

  expect(look).toEqual({
    background: ["orange", "orange", "orange"],
    topLeft: "dark",
    bottomLeft: "dark",
    bottomRight: "dark",
    topRight: "orange",
    darkAroundTopRight: true,
  });
});
