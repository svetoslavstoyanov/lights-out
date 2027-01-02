import { readFileSync } from "node:fs";
import { join } from "node:path";
import { expect, type Locator, type Page } from "@playwright/test";
import { repositoryRoot } from "./commands.ts";
import { readSetting } from "./instance.ts";

// The status page as a visitor meets it, with the names and texts from "Status page" in plan.md.

/** The product name of this checkout. It is a setting, so it is never written in a test. */
export function productName(): string {
  const name =
    process.env.PRODUCT_NAME ?? readSetting(join(repositoryRoot, ".env"), "PRODUCT_NAME");
  if (!name) throw new Error("PRODUCT_NAME is not set");
  return name;
}

/** The support address of this checkout. Also a setting. */
export function supportEmail(): string {
  const address =
    process.env.SUPPORT_EMAIL ?? readSetting(join(repositoryRoot, ".env"), "SUPPORT_EMAIL");
  if (!address) throw new Error("SUPPORT_EMAIL is not set");
  return address;
}

export const appVersion = (): string =>
  JSON.parse(readFileSync(join(repositoryRoot, "package.json"), "utf8")).version;

/** The address of the second web server, whose API address has nothing listening. */
export function offlineUrl(): string {
  const port = process.env.TEST_OFFLINE_WEB_PORT;
  expect(port, "TEST_OFFLINE_WEB_PORT is not set, so no test app is running").toBeDefined();
  return `http://127.0.0.1:${port}`;
}

export const messages = {
  databaseDown: {
    title: "The database cannot be reached",
    text: "The API works, but the database does not answer. Try again in a moment.",
  },
  unavailable: {
    title: "The service is unavailable",
    text: "The API cannot be used right now, so the state of the database is unknown. Try again in a moment.",
  },
};

const states = {
  working: { api: "Working", database: "Working", message: undefined },
  databaseDown: { api: "Working", database: "Unavailable", message: messages.databaseDown },
  unavailable: { api: "Unavailable", database: "Unknown", message: messages.unavailable },
};

export type State = keyof typeof states;

/**
 * Text that a visitor can see. After a refresh, a message title is also in the announcement for
 * screen readers, which this leaves out.
 */
export const shown = (page: Page, text: string): Locator =>
  page.getByText(text, { exact: true }).and(page.locator(":not([role=status], [role=status] *)"));

export const announcement = (page: Page) => page.getByRole("status");

export const currentState = (page: Page) => page.getByRole("region", { name: "Current state" });

/** The label of an entry in a description list. */
export const term = (scope: Locator, label: string) =>
  scope.locator("dt").filter({ hasText: new RegExp(`^\\s*${label}\\s*$`) });

/** The value that belongs to a label in a description list. */
export const value = (scope: Locator, label: string) =>
  term(scope, label).locator("xpath=following-sibling::dd[1]");

export const refreshButton = (page: Page) =>
  page.getByRole("main").getByRole("button", { name: "Refresh status" });

/** Opens the status page and waits until it can be used. */
export async function openStatus(page: Page, origin = ""): Promise<void> {
  const response = await page.goto(`${origin}/status`, { waitUntil: "networkidle" });
  expect(response?.status(), "the status page itself always answers 200").toBe(200);
  await expect(
    page.getByRole("heading", { level: 1, name: `${productName()} status` }),
  ).toBeVisible();
}

/** Everything the page shows in one of the three states of data-model.md. */
export async function expectState(page: Page, state: State): Promise<void> {
  const { api, database, message } = states[state];
  const main = page.getByRole("main");

  await expect(
    currentState(page).getByRole("heading", { level: 2, name: "Current state" }),
  ).toBeVisible();
  await expect(value(currentState(page), "API"), "state of the API").toHaveText(api);
  await expect(value(currentState(page), "Database"), "state of the database").toHaveText(database);

  for (const other of Object.values(messages)) {
    const count = other === message ? 1 : 0;
    await expect(shown(page, other.title), `message "${other.title}"`).toHaveCount(count);
    await expect(shown(page, other.text)).toHaveCount(count);
  }

  await expect(value(main, "Version")).toHaveText(appVersion());
  // No report arrived when the service is unavailable, so there is no time of a check.
  await expect(term(main, "Last checked")).toHaveCount(state === "unavailable" ? 0 : 1);
  await expect(refreshButton(page)).toBeVisible();
}

/** The time of the last check, as the page writes it: in UTC, on a 24-hour clock. */
export async function lastChecked(page: Page): Promise<number> {
  const time = value(page.getByRole("main"), "Last checked").locator("time");
  await expect(time).toHaveText(
    /^[A-Z][a-z]{2} \d{1,2}, \d{4}, (?:[01]\d|2[0-3]):[0-5]\d:[0-5]\d UTC$/,
  );
  return Date.parse((await time.textContent())!.trim());
}

/** The picture before the words of a state or a message, which screen readers leave out. */
const icons = "svg, img, [aria-hidden=true]";

/**
 * Each state of a part has its words and an icon. Returns the pictures of the icons with all colours
 * replaced, as a player sees them who cannot tell the colours apart.
 */
export async function stateIcons(page: Page): Promise<string[]> {
  await page.emulateMedia({ forcedColors: "active" });
  const pictures = [];
  for (const part of ["API", "Database"]) {
    const icon = value(currentState(page), part).locator(icons).first();
    await expect(icon, `icon of the state of the ${part}`).toBeVisible();
    pictures.push((await icon.screenshot()).toString("base64"));
  }
  await page.emulateMedia({ forcedColors: null });
  return pictures;
}

/** A message of a state starts with an icon, left of its title. */
export async function expectMessageIcon(page: Page, title: string): Promise<void> {
  const words = shown(page, title);
  await expect(words).toBeVisible();
  const found = await words.evaluate((element, selector) => {
    const line = element.getBoundingClientRect();
    return [...document.querySelectorAll(`main :is(${selector})`)].filter((icon) => {
      const box = icon.getBoundingClientRect();
      return (
        box.width >= 12 &&
        box.right <= line.left + 1 &&
        box.right > line.left - 40 &&
        box.top < line.bottom &&
        box.bottom > line.top
      );
    }).length;
  }, icons);
  expect(found, `icon before "${title}"`).toBeGreaterThan(0);
}
