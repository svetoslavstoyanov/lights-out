import { type Locator, type Page } from "@playwright/test";
import { expect, test } from "../support/connection.ts";
import { expectNoAccessibilityViolations } from "../support/accessibility.ts";
import {
  announcement,
  appVersion,
  currentState,
  expectState,
  holdRequests,
  messages,
  offlineUrl,
  openStatus,
  refreshButton,
  value,
} from "../support/status.ts";

const modes = ["light", "dark"] as const;

/** The button, whatever its name is at the moment. It is the only one of the page. */
const button = (page: Page) => page.getByRole("main").getByRole("button");

async function tabTo(page: Page, target: Locator): Promise<void> {
  for (let presses = 0; presses < 20; presses++) {
    await page.keyboard.press("Tab");
    if (await target.evaluate((element) => element === document.activeElement)) return;
  }
  throw new Error("The keyboard does not reach the refresh button");
}

for (const mode of modes) {
  test(`SC-006 the working status page has no accessibility errors in ${mode} mode`, async ({
    page,
  }) => {
    await page.emulateMedia({ colorScheme: mode });
    await openStatus(page);
    await expectState(page, "working");
    await expectNoAccessibilityViolations(page);
  });

  test(`SC-006 the unavailable status page has no accessibility errors in ${mode} mode`, async ({
    page,
  }) => {
    await page.emulateMedia({ colorScheme: mode });
    await openStatus(page, offlineUrl());
    await expectState(page, "unavailable");
    await expectNoAccessibilityViolations(page);

    await refreshButton(page).click();
    await expect(announcement(page)).toHaveText(messages.unavailable.title);
    await expectNoAccessibilityViolations(page);
  });

  test(`SC-006 the status page has no accessibility errors while checking, in ${mode} mode`, async ({
    page,
  }) => {
    await page.emulateMedia({ colorScheme: mode, reducedMotion: "reduce" });
    await openStatus(page);
    const network = await holdRequests(page);
    try {
      await refreshButton(page).click();
      await expect(button(page)).toHaveAccessibleName("Checking…");
      await expectNoAccessibilityViolations(page);
    } finally {
      network.release();
    }
  });
}

test("US2 the keyboard reaches the refresh button, and its focus can be seen", async ({ page }) => {
  await openStatus(page);
  const target = refreshButton(page);
  const box = (await target.boundingBox())!;
  // With room around the button for the focus ring.
  const clip = {
    x: box.x - 6,
    y: box.y - 6,
    width: box.width + 12,
    height: box.height + 12,
  };
  const before = await page.screenshot({ clip, animations: "disabled" });

  await tabTo(page, target);
  await expect(target).toBeFocused();
  await expect
    .poll(async () => (await page.screenshot({ clip, animations: "disabled" })).equals(before), {
      message: "the button looks the same with and without focus",
    })
    .toBe(false);
});

for (const key of ["Enter", "Space"]) {
  test(`US2 ${key} refreshes the status, which is announced and keeps the focus`, async ({
    page,
  }) => {
    await openStatus(page);
    const width = (await refreshButton(page).boundingBox())!.width;
    await tabTo(page, refreshButton(page));

    const network = await holdRequests(page);
    try {
      await page.keyboard.press(key);

      // While it checks: the button says so and keeps focus, and the old result stays.
      await expect(button(page)).toHaveAccessibleName("Checking…");
      await expect(button(page)).toContainText("Checking…");
      await expect(button(page)).toHaveAttribute("aria-disabled", "true");
      await expect(button(page)).not.toHaveAttribute("disabled");
      await expect(button(page)).toBeFocused();
      await expect(announcement(page)).toHaveText("Checking…");
      await expect(value(currentState(page), "API")).toHaveText("Working");
      await expect(value(currentState(page), "Database")).toHaveText("Working");
      await expect(value(page.getByRole("main"), "Version")).toHaveText(appVersion());
      expect((await button(page).boundingBox())!.width, "width while checking").toBeCloseTo(
        width,
        0,
      );

      // More presses do nothing.
      await expect.poll(() => network.held.length).toBeGreaterThan(0);
      await page.waitForTimeout(500);
      const asked = network.held.length;
      await page.keyboard.press(key);
      await page.keyboard.press(key);
      await page.waitForTimeout(500);
      expect(network.held.slice(asked), "requests of the extra presses").toEqual([]);
    } finally {
      network.release();
    }

    // The same result as before is announced too.
    await expect(announcement(page)).toHaveText("Everything is working");
    await expect(refreshButton(page)).toBeFocused();
    await expect(refreshButton(page)).not.toHaveAttribute("aria-disabled", "true");
    await expectState(page, "working");
  });
}

test("US2 the icon turns while checking, unless the visitor asks for reduced motion", async ({
  page,
}) => {
  const turning = () =>
    button(page).evaluate(
      (element) =>
        element.getAnimations({ subtree: true }).filter((one) => one.playState === "running")
          .length,
    );

  for (const reducedMotion of ["no-preference", "reduce"] as const) {
    await page.emulateMedia({ reducedMotion });
    await openStatus(page);
    const network = await holdRequests(page);
    try {
      await refreshButton(page).click();
      await expect(button(page)).toHaveAccessibleName("Checking…");
      if (reducedMotion === "reduce") {
        // A change of colour may still be running just after the press.
        await expect.poll(turning, { message: "moving with reduced motion" }).toBe(0);
      } else {
        await page.waitForTimeout(1000);
        expect(await turning(), "the loading icon turns").toBeGreaterThan(0);
      }
    } finally {
      network.release();
    }
    await expect(announcement(page)).toHaveText("Everything is working");
    await page.unrouteAll({ behavior: "wait" });
  }
});

for (const state of ["working", "unavailable"] as const) {
  // WCAG 2.2 AA "Reflow", which the automatic check does not test.
  test(`SC-006 the ${state} status page fits a screen of 320 pixels`, async ({ page }) => {
    await page.setViewportSize({ width: 320, height: 640 });
    await openStatus(page, state === "working" ? "" : offlineUrl());
    await expectState(page, state);
    expect(
      await page.evaluate(() => document.documentElement.scrollWidth),
      "width of the page's content",
    ).toBeLessThanOrEqual(320);
  });
}
