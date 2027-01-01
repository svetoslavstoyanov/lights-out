import {
  zEmailLinkCheckRequest,
  zLogInRequest,
  zSignUpRequest,
} from "@lights-out/api-client/rules";

// What a field must be, by hand: the description of the API has only its type and that an email address
// is one. Each length and pattern is the same as in AccountRules.cs, EmailRules.cs and LogInRules.cs of
// the API, which checks every request again. Whoever changes one changes both.
//
// A field without text is `required` in findFieldErrors. Only the API says that also about a new
// password of spaces, and only the API knows the common passwords.

/** Stricter than the API: "Checks in the browser" in specs/002-accounts/plan.md. */
export const email = zSignUpRequest.shape.email.max(254);

/** The password of an account. One that breaks the other rules for new ones is only a wrong password. */
export const password = zLogInRequest.shape.password.max(128);

export const newPassword = zSignUpRequest.shape.password
  .min(12)
  .max(128)
  .regex(/^[ -~]+$/);

export const displayName = zSignUpRequest.shape.displayName
  .min(3)
  .max(20)
  .regex(/^[A-Za-z0-9]+([-_][A-Za-z0-9]+)*$/);

/** The token of a link in an email. */
export const token = zEmailLinkCheckRequest.shape.token.max(100);
