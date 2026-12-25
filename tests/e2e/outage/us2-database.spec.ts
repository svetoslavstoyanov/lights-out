import { readFileSync } from "node:fs";
import { join } from "node:path";
import { type Page } from "@playwright/test";
import { expect, test } from "../support/connection.ts";
import { expectNoAccessibilityViolations } from "../support/accessibility.ts";
import { repositoryRoot } from "../support/commands.ts";
import { containers, docker, instanceSetting, readSetting } from "../support/instance.ts";
import {
  announcement,
  expectState,
  lastChecked,
  messages,
  openStatus,
  refreshButton,
  shown,
} from "../support/status.ts";

// These tests stop a database: only the one of this checkout's browser tests, never the one that
// is used for development. They run one at a time, and always start it again.

/** The PostgreSQL container of the running test mode. */
function testDatabase(): string {
  const name = instanceSetting(repositoryRoot, "INSTANCE_NAME");
  if (!/^lights-out-[a-z0-9]{8}$/.test(name)) throw new Error(`Unexpected INSTANCE_NAME: ${name}`);
  const found = containers(`${name}-test`).find((one) => one.image.includes("postgres"));
  if (!found) throw new Error(`No running PostgreSQL in the Compose project ${name}-test`);
  return found.id;
}

function isReady(id: string): boolean {
  const user = readSetting(join(repositoryRoot, ".env"), "POSTGRES_USER")!;
  try {
    docker("exec", id, "pg_isready", "--host=127.0.0.1", `--username=${user}`);
    return true;
  } catch {
    return false;
  }
}

async function withStoppedDatabase(page: Page, use: (start: () => Promise<void>) => Promise<void>) {
  await openStatus(page);
  await expectState(page, "working");

  const id = testDatabase();
  const start = async () => {
    docker("start", id);
    await expect.poll(() => isReady(id), { timeout: 60_000 }).toBe(true);
  };
  docker("stop", id);
  try {
    await use(start);
  } finally {
    await start();
  }
}

/** Presses refresh and waits for the answer, which is announced. */
async function refresh(page: Page, expected: string): Promise<void> {
  await refreshButton(page).click();
  await expect(announcement(page)).toHaveText(expected, { timeout: 15_000 });
}

test("US2-AS2 a stopped database is shown after a refresh, and the rest of the page keeps working", async ({
  page,
}) => {
  test.setTimeout(3 * 60_000);
  await withStoppedDatabase(page, async (start) => {
    const before = await lastChecked(page);
    await page.waitForTimeout(1100);
    await refreshButton(page).focus();
    await page.keyboard.press("Enter");

    await expect(announcement(page)).toHaveText(messages.databaseDown.title, { timeout: 15_000 });
    await expectState(page, "databaseDown");
    await expect(shown(page, messages.databaseDown.title)).toBeVisible();
    await expect(shown(page, messages.databaseDown.text)).toBeVisible();
    expect(await lastChecked(page), "the API still reports").toBeGreaterThan(before);
    await expect(refreshButton(page)).toBeFocused();
    await expect(refreshButton(page)).toBeEnabled();

    // Loading the whole page again gives the same.
    await page.reload({ waitUntil: "networkidle" });
    await expectState(page, "databaseDown");

    await start();
    await refresh(page, "Everything is working");
    await expectState(page, "working");
  });
});

for (const mode of ["light", "dark"] as const) {
  test(`SC-006 the status page with a stopped database has no accessibility errors in ${mode} mode`, async ({
    page,
  }) => {
    test.setTimeout(3 * 60_000);
    await page.emulateMedia({ colorScheme: mode });
    await withStoppedDatabase(page, async () => {
      await refresh(page, messages.databaseDown.title);
      await expectState(page, "databaseDown");
      await expectNoAccessibilityViolations(page);
    });
  });
}

test("US2 FR-011 the message about a stopped database is in the test language too", async ({
  page,
  context,
  baseURL,
}) => {
  test.setTimeout(3 * 60_000);
  await withStoppedDatabase(page, async () => {
    await context.addCookies([{ name: "PARAGLIDE_LOCALE", value: "en-XA", url: baseURL! }]);
    await page.goto("/status", { waitUntil: "networkidle" });
    await expect(page.locator("html")).toHaveAttribute("lang", "en-XA");

    const file = join(repositoryRoot, "apps/web/messages/en-XA.json");
    const translated = JSON.parse(readFileSync(file, "utf8"));
    for (const key of ["status_database_down_title", "status_database_down_text"]) {
      await expect(page.getByText(translated[key], { exact: true })).toBeVisible();
    }
    await expect(page.getByText(messages.databaseDown.title)).toHaveCount(0);
    await expect(page.getByText(messages.databaseDown.text)).toHaveCount(0);
  });
});
