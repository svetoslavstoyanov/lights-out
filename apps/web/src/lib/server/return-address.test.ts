import { expect, it } from "vite-plus/test";
import { readReturnAddress } from "./return-address.ts";

const read = (search: string) => readReturnAddress(new URL(`https://example.com/log-in${search}`));
const readNext = (next: string) => read(`?next=${encodeURIComponent(next)}`);

it.each(["", "?next=", "?done=confirmed"])(
  "leads to the account without an address: %j",
  (search) => {
    expect(read(search)).toBe("/account");
  },
);

it.each([
  ["/", "/"],
  ["/status", "/status"],
  ["/terms?from=log-in&page=2", "/terms?from=log-in&page=2"],
  ["/status?back=https://example.net//a", "/status?back=https://example.net//a"],
  // In a form that every header can hold.
  ["/é b?c=ж", "/%C3%A9%20b?c=%D0%B6"],
  ["/a/../status", "/status"],
  // Encoded, these are only letters in a path of this website.
  ["/%2F%2Fexample.net", "/%2F%2Fexample.net"],
  ["/%5C%5Cexample.net", "/%5C%5Cexample.net"],
  ["/@example.net", "/@example.net"],
])("accepts the path %j", (next, expected) => {
  expect(readNext(next)).toBe(expected);
});

it.each([
  "https://example.net/",
  // Even our own.
  "https://example.com/account",
  "https:example.net",
  "example.net",
  "status",
  "?next=/status",
  "javascript:alert(1)",
  "data:text/html,hello",
  "//example.net",
  "///example.net",
  "//",
  "\\\\example.net",
  "/\\example.net",
  "\\/example.net",
  "/status\\example.net",
  // Browsers leave out some control characters, and spaces at the start.
  "/\t/example.net",
  "/\n/example.net",
  "/\r/example.net",
  "/status\r\nSet-Cookie: a=b",
  "/\0/example.net",
  "/\u007f/example.net",
  "\t//example.net",
  " //example.net",
  " /status",
  // Browsers shorten these to "//example.net".
  "/..//example.net",
  "/.//example.net",
  "/%2e%2e//example.net",
  "/a/%2E./%2e//example.net",
  // Not only a path with a query.
  "/status#top",
])("leads to the home page instead of %j", (next) => {
  expect(readNext(next)).toBe("/");
});

it("uses only the first of several addresses", () => {
  expect(read("?next=//example.net&next=/status")).toBe("/");
});
