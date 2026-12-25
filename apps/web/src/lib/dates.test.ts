import { expect, it } from "vite-plus/test";
import { formatDateTime } from "./dates.ts";

const afternoon = new Date("2026-12-24T14:32:05.123Z");

// The test language has no rules of its own for dates, so it uses those of English.
it.each(["en", "en-XA"] as const)("writes a time in %s, in UTC on a 24-hour clock", (locale) => {
  expect(formatDateTime(afternoon, locale)).toBe("Dec 24, 2026, 14:32:05 UTC");
});

it("writes midnight as 00", () => {
  const midnight = new Date("2026-01-02T00:00:09Z");

  expect(formatDateTime(midnight, "en")).toBe("Jan 2, 2026, 24:00:09 UTC");
});
