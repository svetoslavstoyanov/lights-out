import { readFileSync } from "node:fs";
import { join } from "node:path";
import { expect, it } from "vite-plus/test";
import { getErrorMessage, messages } from "./errors.ts";
import { m } from "#lib/paraglide/messages.js";

// The one list of all codes. A code that is added there needs a message.
const contract = readFileSync(
  join(import.meta.dirname, "../../../../specs/001-project-setup/contracts/errors.md"),
  "utf8",
);

/** The text of one chapter. */
const chapter = (title: string) =>
  contract.split(/^## /m).find((text) => text.startsWith(`${title}\n`)) ?? "";

const codes = [
  ...chapter("Codes").matchAll(/^\| `(\w+)` \|/gm),
  // The text below the table names one more.
  ...chapter("Codes").matchAll(/uses `(\w+)`/g),
  ...chapter("In the API client").matchAll(/`code: "(\w+)"`/g),
].map(([, code]) => code);

it("has a message for exactly the codes of the contract", () => {
  // One of each place, in case the document is written differently one day.
  expect(codes).toEqual(
    expect.arrayContaining(["not_found", "request_failed", "service_unavailable"]),
  );
  expect([...messages.keys()].toSorted()).toEqual(codes.toSorted());
});

it.each(codes)("has a text of its own for %s", (code) => {
  const others = codes.filter((other) => other !== code).map(getErrorMessage);

  expect(getErrorMessage(code)).not.toBe("");
  expect([...others, m.error_unknown()]).not.toContain(getErrorMessage(code));
});

// The last one is a property that every object has.
it.each(["name_taken", "", "constructor"])("has a general message for the code %j", (code) => {
  expect(getErrorMessage(code)).toBe("Something went wrong. Please try again.");
});
