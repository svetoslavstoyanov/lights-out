import { type BrowserContext } from "@playwright/test";
import {
  createAccount,
  expectAccountPage,
  logInElsewhere,
  logInToAccount,
} from "../support/accounts.ts";
import { expect, test } from "../support/connection.ts";

// Examples for tests that start with a logged-in player.

const session = async (context: BrowserContext) =>
  (await context.cookies()).find((cookie) => cookie.name === "session");

test("a confirmed player is logged in", async ({ page, browser }) => {
  const account = await createAccount(browser);

  await logInToAccount(page, account);

  // Without "Stay logged in", the cookie goes when the browser closes.
  expect((await session(page.context()))?.expires).toBe(-1);
});

test("a player is logged in in two browsers, each with its own session", async ({
  page,
  browser,
}) => {
  const account = await createAccount(browser);
  await logInToAccount(page, account);

  const other = await logInElsewhere(browser, account);

  const [first, second] = [await session(page.context()), await session(other.context)];
  expect(second?.value).toBeTruthy();
  expect(second?.value).not.toBe(first?.value);
  await page.reload();
  await expectAccountPage(page, account);
  await other.context.close();
});

test("a player is logged in with Stay logged in", async ({ page, browser }) => {
  const account = await createAccount(browser);

  await logInToAccount(page, account, { stay: true });

  expect((await session(page.context()))?.expires).toBeGreaterThan(Date.now() / 1000);
});
