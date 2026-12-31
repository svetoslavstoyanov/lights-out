import { once } from "node:events";
import { createServer } from "node:http";
import type { AddressInfo } from "node:net";
import { type Page } from "@playwright/test";
import { main } from "./accounts.ts";

// A form of this app, sent from someone else's website. The app refuses it only in its production
// build (specs/003-profile-account-deletion/research.md 11), which the browser tests run.

const inAttribute = (one: string) => one.replaceAll("&", "&amp;").replaceAll('"', "&quot;");

/** A website of someone else with a form that sends `fields` to `action`. */
async function withOtherForm(
  action: string,
  fields: [string, string][],
  use: (url: string) => Promise<void>,
): Promise<void> {
  const inputs = fields
    .map(
      ([name, one]) =>
        `<input type="hidden" name="${inAttribute(name)}" value="${inAttribute(one)}">`,
    )
    .join("");
  const server = createServer((_request, response) => {
    response.setHeader("content-type", "text/html");
    response.end(
      `<!doctype html><title>Another website</title><form method="post" action="${inAttribute(action)}">${inputs}<button>Win a prize</button></form>`,
    );
  });
  await once(server.listen(0, "127.0.0.1"), "listening");
  try {
    await use(`http://localhost:${(server.address() as AddressInfo).port}`);
  } finally {
    server.closeAllConnections();
    server.close();
  }
}

/** Where the one form of the page goes, and what the browser would send with it. */
export const formOf = (page: Page) =>
  main(page)
    .locator("form")
    .evaluate((form: HTMLFormElement) => ({
      action: form.action,
      fields: [...new FormData(form)].map(([name, one]) => [name, String(one)] as [string, string]),
    }));

/** Sends this form from another website, and returns the status of the app's answer. */
export async function sendFromOtherWebsite(page: Page, form: Awaited<ReturnType<typeof formOf>>) {
  let status: number | undefined;
  await withOtherForm(form.action, form.fields, async (url) => {
    await page.goto(url);
    const answered = page.waitForResponse((one) => one.request().method() === "POST");
    await page.getByRole("button", { name: "Win a prize" }).click();
    status = (await answered).status();
  });
  return status;
}
