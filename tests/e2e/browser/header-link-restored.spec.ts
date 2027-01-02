import { createAccount, heading, logInToAccount } from "../support/accounts.ts";
import { bannerLink } from "../support/checks.ts";
import { expect, test } from "../support/connection.ts";
import { productName } from "../support/status.ts";

// A page that the browser kept and shows again with its back button (the back/forward cache) has
// not navigated, and the header still has to ask again. Playwright turns that cache off, so this
// file has a browser of its own.
test.use({
  channel: "chromium",
  launchOptions: { ignoreDefaultArgs: ["--disable-back-forward-cache"] },
});

test("US3-AS2 FR-011 a page shown again by the back button asks again who is logged in", async ({
  page,
  context,
  browser,
}) => {
  test.setTimeout(90_000);
  const account = await createAccount(browser);
  await logInToAccount(page, account);
  await page.goto("/terms", { waitUntil: "networkidle" });
  const links = page.getByRole("banner").getByRole("link");
  await expect(links).toHaveText([productName(), "Account"]);
  await page.evaluate(() => Object.assign(window, { keptByTheBrowser: true }));

  // A plain file, so the browser itself leaves the app.
  await page.getByRole("contentinfo").getByRole("link", { name: "Licences", exact: true }).click();
  await expect(page).toHaveURL("/licences/third-party.txt");
  await context.clearCookies();
  await page.goBack({ waitUntil: "commit" });

  await expect(page).toHaveURL("/terms");
  await expect(heading(page)).toHaveText("Terms of use");
  // Otherwise the page was loaded again, and this test would prove nothing.
  expect(await page.evaluate(() => "keptByTheBrowser" in window), "the page was kept").toBe(true);
  await expect(links).toHaveText([productName(), "Log in"]);
  await expect(bannerLink(page, "Log in")).toBeVisible();
});
