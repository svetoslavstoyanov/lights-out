import { render } from "svelte/server";
import { expect, it } from "vite-plus/test";
import type { PageData } from "./$types";
import Page from "./+page.svelte";

const lastChecked = { dateTime: "2026-12-24T14:32:05.000Z", value: "Time of the check" };

const working: PageData = {
  productName: "Test Product",
  supportEmail: "support@example.com",
  appVersion: "1.2.3",
  state: "working",
  api: "working",
  database: "working",
  version: "1.2.3",
  lastChecked,
};
const databaseDown: PageData = { ...working, state: "databaseDown", database: "unavailable" };
const serviceUnavailable: PageData = {
  ...working,
  state: "serviceUnavailable",
  api: "unavailable",
  database: "unknown",
  lastChecked: undefined,
};

/** The page as the server sends it: its title, and its texts with "|" between elements. */
function show(data: PageData) {
  const { head, body } = render(Page, { props: { data, params: {}, form: null } });
  const texts = body
    .replaceAll(/<!--.*?-->/g, "")
    .split(/<[^>]*>/)
    .map((text) => text.trim())
    .filter(Boolean);
  return { head, body, texts: texts.join("|") };
}

it.each([
  ["working", working, "API|Working|Database|Working|Version|1.2.3|Last checked|Time of the check"],
  [
    "databaseDown",
    databaseDown,
    "API|Working|Database|Unavailable|Version|1.2.3|Last checked|Time of the check",
  ],
  ["serviceUnavailable", serviceUnavailable, "API|Unavailable|Database|Unknown|Version|1.2.3"],
] as const)("shows the parts and details when the state is %s", (_, data, expected) => {
  const { head, texts } = show(data);

  expect(head).toContain("<title>Status - Test Product</title>");
  expect(texts).toContain("Test Product status|Test Product uses an API");
  expect(texts).toContain(`Current state|${expected}|Refresh status`);
});

it.each([
  ["working", working, []],
  ["databaseDown", databaseDown, ["The database cannot be reached"]],
  ["serviceUnavailable", serviceUnavailable, ["The service is unavailable"]],
] as const)("shows only the message of the state %s", (_, data, expected) => {
  const titles = ["The database cannot be reached", "The service is unavailable"];
  const { texts } = show(data);
  expect(titles.filter((title) => texts.split("|").includes(title))).toEqual(expected);
});

it("leaves the landmark and the announcements to the layout", () => {
  expect(show(databaseDown).body).not.toMatch(/<main| role="status"/);
});
