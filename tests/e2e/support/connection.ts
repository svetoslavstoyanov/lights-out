import { randomBytes } from "node:crypto";
import { test as base } from "@playwright/test";

// The web servers of the test copy read the visitor's address from X-Forwarded-For, and fail
// without it on every page that calls the API. Every limit counts by that address, so each test
// has its own. Browser tests take `test` from here instead of from Playwright.

export { expect } from "@playwright/test";

/** An address that no real computer has (RFC 3849). An IPv6 connection counts by its first half. */
export function newAddress(): string {
  const [first, second] = randomBytes(4).toString("hex").match(/.{4}/g)!;
  return `2001:db8:${first}:${second}::1`;
}

/** For requests without a page, such as `fetch`, and for a second visitor in one test. */
export const connectionHeaders = (address = newAddress()) => ({ "X-Forwarded-For": address });

/** Pages, new contexts and `request` of one test all come from `address`. */
export const test = base.extend<{ address: string }>({
  // eslint-disable-next-line no-empty-pattern
  address: async ({}, use) => use(newAddress()),
  extraHTTPHeaders: async ({ extraHTTPHeaders, address }, use) =>
    use({ ...extraHTTPHeaders, ...connectionHeaders(address) }),
});
