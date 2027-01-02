import { expect, type Page } from "@playwright/test";
import { openStatus, refreshButton } from "./status.ts";

// How a visitor reaches the error pages, without any code made for tests.

/** The reference for support that an error page shows. */
export const traceId = (page: Page) => page.getByRole("main").getByText(/^[0-9a-f]{32}$/);

/** A real error of the web server: the browser sends a form to a page that takes none. */
export async function openUnexpectedError(page: Page): Promise<void> {
  await openStatus(page);
  const [response] = await Promise.all([
    page.waitForNavigation({ waitUntil: "networkidle" }),
    page.evaluate(() => {
      const form = document.body.appendChild(document.createElement("form"));
      form.method = "post";
      form.action = "/status";
      form.submit();
    }),
  ]);
  expect(response?.status()).toBe(405);
  await page.evaluate(() => document.fonts.ready);
}

/** On the status page: loses the connection and asks for a refresh with the keyboard. */
export async function loseConnection(page: Page): Promise<void> {
  await refreshButton(page).focus();
  await page.context().setOffline(true);
  await page.keyboard.press("Enter");
}
