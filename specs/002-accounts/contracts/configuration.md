# Contract: New Settings

These add to [the settings of 001](../../001-project-setup/contracts/configuration.md), which is updated in the same pull request.

| Setting | Used by | Default | Meaning |
|---|---|---|---|
| `LIMIT_LOGINS` | API | 30 | Login attempts from one connection in 15 minutes, together with confirmations |
| `LIMIT_SIGN_UPS` | API | 10 | Sign-ups from one connection in one hour |
| `LIMIT_EMAIL_REQUESTS` | API | 10 | Requests for a confirmation or reset email from one connection in one hour |
| `LIMIT_RESET_EMAILS_PER_ADDRESS` | API | 3 | Emails to one address in one hour after password reset requests, also "Finish signing up" |
| `LIMIT_OTHER_EMAILS_PER_ADDRESS` | API | 3 | Emails to one address in one hour after sign-ups, and the same number again after requests for a new confirmation link. The notice of a changed password has no limit. |
| `TRUSTED_NETWORK` | API | None | A network, besides this computer, that may tell the API the visitor's address |

- All of them are optional, so an existing `.env` keeps working. A limit is a whole number of at least 1.
- `WEB_URL` is made by the project's scripts, like `API_INTERNAL_URL`. It is the address that players use, without a path. The API uses it for email links and to decide whether the cookie is secure. The web app uses it for the header that requires HTTPS, and gets the same value as `ORIGIN`.
- `SMTP_URL` exists since 001. The API now requires it.
- The browser tests' copy of the app has its own Mailpit. Docker chooses both ports.
- In that copy, `ADDRESS_HEADER` is `X-Forwarded-For`, so that each browser test can use its own connection address and tests do not reach the limits of others.
