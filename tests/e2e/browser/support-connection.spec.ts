import { readdirSync, readFileSync } from "node:fs";
import { join } from "node:path";
import { connectionHeaders, expect, newAddress, test } from "../support/connection.ts";

// An example for the page tests. Each test comes from a connection address of its own.

const addresses: string[] = [];
test.describe.configure({ mode: "serial" });

for (const run of ["first", "second"]) {
  test(`the ${run} test sends its own address with every request`, async ({
    page,
    browser,
    request,
    address,
    baseURL,
  }) => {
    const sent = async (other = page) =>
      (await (await other.goto(baseURL!))!.request().allHeaders())["x-forwarded-for"];

    expect(await sent()).toBe(address);
    // Also a second browser of the same test, and requests without a page.
    const context = await browser.newContext();
    expect(await sent(await context.newPage())).toBe(address);
    await context.close();
    expect((await request.get("/status")).status()).toBe(200);

    addresses.push(address);
    expect(new Set(addresses).size).toBe(addresses.length);
  });
}

test("a second visitor can have another address in the same test", async ({ browser, address }) => {
  const other = newAddress();
  const context = await browser.newContext({ extraHTTPHeaders: connectionHeaders(other) });
  const page = await context.newPage();
  const response = await page.goto("/status");

  expect((await response!.request().allHeaders())["x-forwarded-for"]).toBe(other);
  expect(other).not.toBe(address);
  await context.close();
});

// Without it, a test stops working as soon as its page calls the API.
test("every test file of pages takes its connection address from the support", () => {
  const without = ["browser", "outage"].flatMap((folder) => {
    const path = join(import.meta.dirname, "..", folder);
    return readdirSync(path)
      .filter((file) => file.endsWith(".spec.ts"))
      .filter((file) => !readFileSync(join(path, file), "utf8").includes("support/connection.ts"))
      .map((file) => `${folder}/${file}`);
  });

  expect(without).toEqual([]);
});
