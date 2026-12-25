import { readFileSync } from "node:fs";
import { join } from "node:path";
import { type BrowserContext, type Page } from "@playwright/test";
import { expect, test } from "../support/connection.ts";
import { repositoryRoot } from "../support/commands.ts";
import {
  announcement,
  expectState,
  holdRequests,
  messages,
  offlineUrl,
  openStatus,
  productName,
  refreshButton,
  supportEmail,
} from "../support/status.ts";

// The keys and English texts of "Status page" in plan.md.
const english = {
  status_page_title: "Status - {productName}",
  status_title: "{productName} status",
  status_intro:
    "{productName} uses an API to answer requests and a database to store data. This page shows whether both work.",
  status_current_state: "Current state",
  status_api: "API",
  status_database: "Database",
  status_state_working: "Working",
  status_state_unavailable: "Unavailable",
  status_state_unknown: "Unknown",
  status_database_down_title: messages.databaseDown.title,
  status_database_down_text: messages.databaseDown.text,
  status_service_unavailable_title: messages.unavailable.title,
  status_service_unavailable_text: messages.unavailable.text,
  status_version: "Version",
  status_last_checked: "Last checked",
  status_refresh: "Refresh status",
  status_refreshing: "Checking…",
  status_announce_working: "Everything is working",
};

const accented = /[\u00C0-\u017F]/;
const placeholders = (text: string) => (text.match(/\{[^}]*\}/g) ?? []).toSorted();

const translations = (language: string): Record<string, string> =>
  JSON.parse(readFileSync(join(repositoryRoot, `apps/web/messages/${language}.json`), "utf8"));

/** The way a language is chosen: the cookie of the translation library. */
const chooseTestLanguage = (context: BrowserContext, url: string) =>
  context.addCookies([{ name: "PARAGLIDE_LOCALE", value: "en-XA", url }]);

/** Every text of the page: its title, what is written in it and the names given in attributes. */
const texts = (page: Page) =>
  page.evaluate(() => {
    const found = [document.title];
    const walker = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);
    while (walker.nextNode()) {
      const parent = walker.currentNode.parentElement!;
      // The time is written by the date formatter, not by a translation file.
      if (parent.closest("script, style, time") || !parent.checkVisibility()) continue;
      found.push(walker.currentNode.textContent!);
    }
    for (const element of document.body.querySelectorAll("*")) {
      for (const name of ["aria-label", "title", "alt", "placeholder"]) {
        found.push(element.getAttribute(name) ?? "");
      }
    }
    return found.map((text) => text.trim()).filter((text) => /\p{L}/u.test(text));
  });

test("US2 FR-011 every text of the status page is in the translation files, in both languages", () => {
  const source = translations("en");
  const changed = translations("en-XA");

  for (const [key, text] of Object.entries(english)) {
    expect.soft(source[key], `${key} in en.json`).toBe(text);
    expect.soft(changed[key] ?? "", `${key} in en-XA.json`).toMatch(accented);
    expect
      .soft(placeholders(changed[key] ?? ""), `placeholders of ${key}`)
      .toEqual(placeholders(text));
  }
});

test("US2 FR-011 every text of the status page changes in the test language", async ({
  page,
  context,
  baseURL,
}) => {
  await openStatus(page);
  await expectState(page, "working");
  const inEnglish = await texts(page);

  await chooseTestLanguage(context, baseURL!);
  await page.reload({ waitUntil: "networkidle" });
  await expect(page.locator("html")).toHaveAttribute("lang", "en-XA");
  const inTest = await texts(page);

  expect(inTest.length, "as many texts as in English").toBe(inEnglish.length);
  // The product name and the support address are settings, not messages, so they stay as they are.
  const settings = [productName(), supportEmail()];
  expect(
    inTest.filter((text) => inEnglish.includes(text) && !settings.includes(text)),
    "texts that did not change",
  ).toEqual([]);
  expect(
    inTest.filter(
      (text) => !settings.includes(text) && !accented.test(text.replaceAll(productName(), "")),
    ),
    "texts without accents",
  ).toEqual([]);
  // The names of the part that screen readers use come from the same files.
  const translated = translations("en-XA");
  await expect(
    page.getByRole("region", { name: translated.status_current_state, exact: true }),
  ).toBeVisible();
  await expect(page.getByRole("button", { name: translated.status_refresh })).toBeVisible();

  // Also what appears only during and after a refresh.
  const network = await holdRequests(page);
  try {
    await page.getByRole("main").getByRole("button").click();
    await expect(page.getByRole("main").getByRole("button")).toHaveAccessibleName(
      translated.status_refreshing,
    );
    await expect(announcement(page)).toHaveText(translated.status_refreshing);
  } finally {
    network.release();
  }
  await expect(announcement(page)).toHaveText(translated.status_announce_working);
});

test("US2 FR-011 a server without the test language refuses it and stays in English", async ({
  page,
  context,
}) => {
  const url = offlineUrl();
  await chooseTestLanguage(context, url);
  await openStatus(page, url);

  await expect(page.locator("html")).toHaveAttribute("lang", "en");
  await expect(page).toHaveTitle(`Status - ${productName()}`);
  await expectState(page, "unavailable");
  expect(
    (await texts(page)).filter((text) => accented.test(text.replaceAll(productName(), ""))),
    "texts with accents",
  ).toEqual([]);
  // A refused choice is also forgotten, so that the page in the browser does not use it.
  expect(
    (await context.cookies(url)).filter((cookie) => cookie.value === "en-XA"),
    "cookies that still ask for the test language",
  ).toEqual([]);

  await refreshButton(page).click();
  await expect(announcement(page)).toHaveText(messages.unavailable.title);
  await expect(page.locator("html")).toHaveAttribute("lang", "en");
});
