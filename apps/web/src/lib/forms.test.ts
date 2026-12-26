import { expect, it } from "vite-plus/test";
import { z } from "zod";
import { zSignUpRequest } from "@lights-out/api-client/rules";
import { findErrors, toTexts } from "./forms.ts";
import { m } from "#lib/paraglide/messages.js";

const { email, password, displayName, termsVersion } = zSignUpRequest.shape;
const rules = { email, password, displayName, termsVersion, isAtLeast16: z.literal(true) };
const right = {
  email: "name@example.com",
  password: "a good password",
  displayName: "Max-1",
  termsVersion: "2026-12-25",
  isAtLeast16: true,
};
const find = (wrong: Record<string, unknown>) => findErrors(rules, { ...right, ...wrong });

it("finds nothing wrong with right details", () => {
  expect(find({})).toEqual({});
});

it.each([
  ["email", "name.example", m.error_field_invalid_email()],
  // Stricter than the API: "Checks in the browser" in specs/002-accounts/plan.md.
  ["email", "name@example", m.error_field_invalid_email()],
  ["password", "short", m.error_field_password_too_short()],
  ["password", "a".repeat(129), m.error_field_password_too_long()],
  ["password", "a good pässword", m.error_field_password_invalid_characters()],
  ["displayName", "ab", m.error_field_display_name_too_short()],
  ["displayName", "a".repeat(21), m.error_field_display_name_too_long()],
  ["displayName", "a--b", m.error_field_display_name_invalid_characters()],
  ["isAtLeast16", false, m.error_field_must_accept()],
])("says what is wrong with the %s %j", (field, value, text) => {
  expect(find({ [field]: value })).toEqual({ [field]: [text] });
});

it("shows every rule that a field breaks, each once", () => {
  expect(find({ password: "short-é" })).toEqual({
    password: [m.error_field_password_too_short(), m.error_field_password_invalid_characters()],
  });
  expect(find({ email: `${"a".repeat(260)}` })).toEqual({
    email: [m.error_field_invalid_email(), m.error_field_too_long()],
  });
});

// Not also "too short" or "not an email address", as in contracts/errors.md.
it.each(["email", "password", "displayName"])("asks only for the %s when it is empty", (field) => {
  expect(find({ [field]: "" })).toEqual({ [field]: [m.error_field_required()] });
  expect(find({ [field]: undefined })).toEqual({ [field]: [m.error_field_required()] });
});

it("asks to accept the terms when no version was accepted", () => {
  expect(find({ termsVersion: "" })).toEqual({ termsVersion: [m.error_field_terms_required()] });
});

it("reports all wrong fields together", () => {
  expect(Object.keys(find({ email: "", password: "", isAtLeast16: false }))).toEqual([
    "email",
    "password",
    "isAtLeast16",
  ]);
});

it("writes the same text only once", () => {
  expect(toTexts("password", ["too_common", "unknown", "other", "too_common"])).toEqual([
    m.error_field_too_common(),
    m.error_field_unknown(),
  ]);
});
