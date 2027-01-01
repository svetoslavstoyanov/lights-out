import { type Page } from "@playwright/test";
import { checkPage, skipLink } from "../support/checks.ts";
import { expect, test } from "../support/connection.ts";
import { openStatus, refreshButton, supportEmail } from "../support/status.ts";

// The check of the status page, as pages.spec.ts has it for the other pages. It has a file of its
// own, because a tooling test looks for its name in the output of verify:browser.

const footerLink = (page: Page, name: string) =>
  page.getByRole("contentinfo").getByRole("link", { name, exact: true });

test("SC-006 the status page, with its footer and the skip link", async ({ page }) => {
  await checkPage(page, "/status", {
    controls: [
      ["refresh button", refreshButton(page)],
      ["support address", footerLink(page, supportEmail())],
      ["terms link", footerLink(page, "Terms of use")],
      ["privacy link", footerLink(page, "Privacy policy")],
      ["licences link", footerLink(page, "Licences")],
    ],
  });

  // The skip link leads past the header to the content.
  await page.context().clearCookies();
  await openStatus(page);
  await page.keyboard.press("Tab");
  await expect(skipLink(page)).toBeFocused();
  await page.keyboard.press("Enter");
  await expect(page.getByRole("main")).toBeFocused();
});
