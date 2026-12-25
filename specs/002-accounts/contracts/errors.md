# Contract: Error Codes of Accounts

The format and rules are those of [001](../../001-project-setup/contracts/errors.md). This feature adds the codes below and one optional field: `retryAfter`, the number of seconds until the next try. It is present only with status 429 and has the same value as the `Retry-After` header. The contract of 001 gets the new field in the same pull request.

## Codes

| Code | Status | Meaning |
|---|---|---|
| `invalid_credentials` | 401 | Wrong password or unknown email address |
| `not_logged_in` | 401 | The request needs a valid session |
| `email_not_confirmed` | 403 | The password is right, but the email address is not confirmed |
| `login_locked` | 429 | Too many failed logins for this email address, with or without an account |
| `too_many_requests` | 429 | Too many requests from this connection |
| `wrong_password` | 400 | The link is valid, but the password for confirming is wrong |
| `link_unknown`, `link_used`, `link_replaced`, `link_expired` | 400 | Why a link does not work |

## Field codes

| Code | Fields | Meaning |
|---|---|---|
| `required` | All | Missing or empty |
| `too_short`, `too_long` | `password`, `displayName`, `email` | Outside the allowed length |
| `invalid_email` | `email` | Not an email address |
| `invalid_characters` | `displayName`, a new `password` | Other characters than allowed, or in a display name a separator in the wrong place |
| `taken` | `displayName` | Another account has it |
| `too_common` | `password` | On the list of common passwords |
| `must_accept` | `isAtLeast16` | Not true |
| `outdated` | `termsVersion`, `privacyVersion` | Not the current version |

## Rules

- `POST /accounts`, `/confirmation-emails` and `/password-reset-emails` never say whether an email address has an account. This also holds when a limit of emails for that address is reached: the answer stays 202.
- `taken` never belongs to the visitor's own unconfirmed sign-up, so that signing up again with the same details works. This is the one accepted exception to the rule above (FR-011): someone who enters both the email address and the display name of an unconfirmed account can notice that it exists.
- A login with a password that is too short or has other characters than allowed is `invalid_credentials`, not `validation_failed`. In the same way, confirming with one is `wrong_password`.
