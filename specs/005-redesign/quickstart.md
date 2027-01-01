# Quickstart: check the redesign

```bash
node scripts/setup.ts   # once
vp run start
vp run verify           # all checks, with the download limits
```

The start command prints the address of the app and of the mail inbox.

## By hand

| Step | Expected |
|---|---|
| Set the system to light mode and open any page | The dark look |
| Sign up, confirm, log in, reset the password at 1280 and 390 px | Each page matches its board, steps and texts as before |
| Open account, legal, status and unknown pages | Each matches its board |
| Use 320 px, 200% text, blocked fonts and forced colours | Readable, nothing cut off, no sideways scrolling |
| Open `/terms` logged out, then logged in | "Log in", then "Account" |
| Log in, log out, delete an account | The next page already has the right link |
| Block `/session` in DevTools | Pages work, neither link, nothing moves |
| Print preview of the terms | Readable |

## Session is not kept alive (SC-005)

An automated API test sets the clock near the time limit, calls `getSession`, and checks that the session ends at the same time. Details: [contracts/session-check.md](contracts/session-check.md).
