import { expect, test } from "../support/connection.ts";
import {
  announcement,
  expectState,
  lastChecked,
  messages,
  offlineUrl,
  openStatus,
  productName,
  refreshButton,
  shown,
} from "../support/status.ts";

test("US2-AS1 the status page shows that the API and database work, and the version", async ({
  page,
}) => {
  const product = productName();
  await openStatus(page);

  await expect(page).toHaveTitle(`Status - ${product}`);
  await expect(
    shown(
      page,
      `${product} uses an API to answer requests and a database to store data. This page shows whether both work.`,
    ),
  ).toBeVisible();
  await expectState(page, "working");
  await expect(refreshButton(page)).toBeEnabled();
  // Nothing is announced before a refresh.
  await expect(announcement(page)).toHaveCount(1);
  await expect(announcement(page)).toHaveText("");

  const first = await lastChecked(page);
  expect(Math.abs(Date.now() - first), "the check was just now").toBeLessThan(2 * 60_000);

  // The report is asked for again each time, so a later visit shows a later time.
  await page.waitForTimeout(1100);
  await page.reload({ waitUntil: "networkidle" });
  expect(await lastChecked(page)).toBeGreaterThan(first);
});

test("US2-AS3 without an API the page loads and says that the service is unavailable", async ({
  page,
}) => {
  await openStatus(page, offlineUrl());

  await expect(page).toHaveTitle(`Status - ${productName()}`);
  await expectState(page, "unavailable");
  await expect(shown(page, messages.unavailable.title)).toBeVisible();
  await expect(shown(page, messages.unavailable.text)).toBeVisible();
  // The reason of the failure is not for visitors.
  await expect(page.locator("body")).not.toContainText(/ECONNREFUSED|fetch failed|127\.0\.0\.1/i);

  // The rest of the page keeps working: a refresh ends and says the result again.
  await refreshButton(page).click();
  await expect(announcement(page)).toHaveText(messages.unavailable.title);
  await expect(refreshButton(page)).toBeEnabled();
  await expectState(page, "unavailable");
});
