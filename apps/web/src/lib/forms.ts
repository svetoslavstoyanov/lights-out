import type { z } from "zod";
import { getFieldMessage } from "#lib/errors.ts";

/** What each field must be. The names are those of the API, so that errors of both fit. */
export type Rules = Record<string, z.ZodType>;

/** The texts to show at each wrong field. */
export type FieldErrors = Partial<Record<string, string[]>>;

/** Why a form was not accepted. The answer of a form action, which is also in the page's HTML. */
export interface FailedForm {
  /** From contracts/errors.md. */
  code: string;
  /** What stands above the form. */
  message: string;
  errors: FieldErrors;
  /** What was typed, never with the password. */
  values: Record<string, string | boolean>;
}

/** What a visitor reads about the codes of one field. Several codes can have the same text. */
export const toTexts = (field: string, codes: string[]): string[] => [
  ...new Set(codes.map((code) => getFieldMessage(field, code))),
];

/** The field code of contracts/errors.md for a rule that Zod found broken. */
function toCode(issue: z.core.$ZodIssue): string {
  switch (issue.code) {
    case "too_small":
      return "too_short";
    case "too_big":
      return "too_long";
    case "invalid_format":
      return issue.format === "email" ? "invalid_email" : "invalid_characters";
    case "invalid_value":
      return "must_accept";
    default:
      return issue.code;
  }
}

/** What is wrong with one field, like the API would say it, or `undefined`. */
export function findFieldErrors(field: string, rule: z.ZodType, value: unknown) {
  // An empty field breaks other rules too, but only this one helps.
  if (value === undefined || value === "") return toTexts(field, ["required"]);
  // One rule at a time: for a whole object, Zod tries to create code, which our security policy blocks.
  const { error } = rule.safeParse(value);
  return error && toTexts(field, error.issues.map(toCode));
}

/** The same for every field. The result is empty when all are right. */
export function findErrors(rules: Rules, values: Record<string, unknown>): FieldErrors {
  const found = Object.entries(rules).map(([field, rule]) => [
    field,
    findFieldErrors(field, rule, values[field]),
  ]);
  return Object.fromEntries(found.filter(([, errors]) => errors));
}
