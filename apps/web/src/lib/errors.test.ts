import { readFileSync } from "node:fs";
import { join } from "node:path";
import { expect, it } from "vite-plus/test";
import { fieldMessages, getErrorMessage, getFieldMessage, messages } from "./errors.ts";
import { m } from "#lib/paraglide/messages.js";

// The lists of all codes. A code that is added there needs a message.
const readContract = (feature: string) =>
  readFileSync(
    join(import.meta.dirname, `../../../../specs/${feature}/contracts/errors.md`),
    "utf8",
  );
const setup = readContract("001-project-setup");
const accounts = readContract("002-accounts");
const profile = readContract("003-profile-account-deletion");

/** The text of one chapter. */
const chapter = (contract: string, title: string) =>
  contract.split(/^## /m).find((text) => text.startsWith(`${title}\n`)) ?? "";

/** What is written as code in the first two cells of each row that starts with it. */
const rows = (contract: string, title: string) =>
  [...chapter(contract, title).matchAll(/^\| (`[^|]+)\|([^|]+)\|/gm)].map((row) =>
    row.slice(1).map((cell) => [...cell.matchAll(/`(\w+)`/g)].map(([, name]) => name!)),
  ) as [string[], string[]][];

const codes = [
  ...rows(setup, "Codes").flatMap(([names]) => names),
  // The text below the table names one more.
  ...[...chapter(setup, "Codes").matchAll(/uses `(\w+)`/g)].map(([, code]) => code!),
  ...[...chapter(setup, "In the API client").matchAll(/`code: "(\w+)"`/g)].map(([, code]) => code!),
  ...rows(accounts, "Codes").flatMap(([names]) => names),
];

/** Each field with each code that it can have. A code can be for "All" fields. */
function readFieldCodes(contract: string): [string, string][] {
  const fieldRows = rows(contract, "Field codes");
  const allFields = [...new Set(fieldRows.flatMap(([, fields]) => fields))];
  return fieldRows.flatMap(([names, fields]) =>
    names.flatMap((code) =>
      // Every field can be missing. The text after "All" may name one as an example.
      (code === "required" ? allFields : fields).map((field): [string, string] => [field, code]),
    ),
  );
}
// Some are in both contracts.
const fieldCodes = [
  ...new Map(
    [...readFieldCodes(accounts), ...readFieldCodes(profile)].map((one) => [one.join(), one]),
  ).values(),
];

it("has a message for exactly the codes of the contracts", () => {
  // One of each place, in case a document is written differently one day.
  expect(codes).toEqual(
    expect.arrayContaining([
      "not_found",
      "request_failed",
      "service_unavailable",
      "login_locked",
      "link_expired",
    ]),
  );
  expect([...messages.keys()].toSorted()).toEqual(codes.toSorted());
});

it.each(codes)("has a text of its own for %s", (code) => {
  const others = codes.filter((other) => other !== code).map((other) => messages.get(other)?.());

  expect(getErrorMessage({ code })).not.toBe("");
  expect([...others, m.error_unknown()]).not.toContain(getErrorMessage({ code }));
});

// The last one is a property that every object has.
it.each(["name_taken", "", "constructor"])("has a general message for the code %j", (code) => {
  expect(getErrorMessage({ code })).toBe("Something went wrong. Please try again.");
});

it("says the same about a locked login for everyone, with both ways out", () => {
  expect(getErrorMessage({ code: "login_locked", retryAfter: 42 })).toBe(
    "Too many attempts. Please wait 15 minutes or reset your password.",
  );
});

// Rounded up, so that the next try is never too early.
it.each([
  [1, "1 minute"],
  [60, "1 minute"],
  [61, "2 minutes"],
  [900, "15 minutes"],
  [3600, "60 minutes"],
])("tells a visitor who has to wait %i seconds to try again in %s", (retryAfter, wait) => {
  expect(getErrorMessage({ code: "too_many_requests", retryAfter })).toBe(
    `Too many attempts. Please try again in ${wait}.`,
  );
});

it("asks a visitor to wait when the time is unknown", () => {
  expect(getErrorMessage({ code: "too_many_requests" })).toBe(
    "Too many attempts. Please try again later.",
  );
});

it("has messages only for the field codes of the contract", () => {
  expect(fieldCodes).toEqual(
    expect.arrayContaining([
      ["email", "required"],
      ["password", "too_long"],
      ["privacyVersion", "outdated"],
      ["currentPassword", "required"],
      ["newPassword", "too_common"],
    ]),
  );
  const allowed = fieldCodes.flatMap(([field, code]) => [code, `${field}.${code}`]);
  expect([...fieldMessages.keys()].filter((key) => !allowed.includes(key))).toEqual([]);
});

it.each(fieldCodes)("has a text for the field %s with the code %s", (field, code) => {
  expect(getFieldMessage(field, code)).not.toBe("");
  expect(getFieldMessage(field, code)).not.toBe(m.error_field_unknown());
});

// The numbers of FR-002 and FR-003 in specs/002-accounts/spec.md.
it.each([
  ["password", "too_short", "Please use at least 12 characters."],
  ["password", "too_long", "Please use at most 128 characters."],
  ["currentPassword", "too_long", "Please use at most 128 characters."],
  ["newPassword", "too_short", "Please use at least 12 characters."],
  ["newPassword", "too_long", "Please use at most 128 characters."],
  ["displayName", "too_short", "Please use at least 3 characters."],
  ["displayName", "too_long", "Please use at most 20 characters."],
])("tells the limit when %s is %s", (field, code, text) => {
  expect(getFieldMessage(field, code)).toBe(text);
});

it("tells which characters a password and a display name can have", () => {
  const [password, newPassword, displayName] = ["password", "newPassword", "displayName"].map(
    (field) => getFieldMessage(field, "invalid_characters"),
  );

  expect(password).toMatch(/a-z.*A-Z.*digits.*spaces.*English keyboard/);
  expect(newPassword).toBe(password);
  expect(displayName).toMatch(/a-z.*A-Z.*digits.*hyphens.*underscores/);
});

it.each([
  ["password", "invalid"],
  ["constructor", "constructor"],
  ["", ""],
])("has a general message for the field %j with the unknown code %j", (field, code) => {
  expect(getFieldMessage(field, code)).toBe("Please check this and change it.");
});
