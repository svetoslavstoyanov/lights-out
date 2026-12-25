# Implementation Plan: Accounts

**Branch**: `002-accounts` | **Date**: 2026-12-25 | **Spec**: [spec.md](./spec.md)

## Summary

Players sign up by email, confirm the address, log in and out, and reset a forgotten password. Every page also gets headers that protect it in the browser.

The browser talks only to the web app. Its forms are SvelteKit form actions, which call the .NET API and pass on one session cookie that page scripts cannot read. The API stores accounts with ASP.NET Core Identity in PostgreSQL. Sessions, email links and the login lock are small tables of our own, because the spec needs behaviour that Identity does not have. The reasons and sources are in [research.md](./research.md).

## Technical Context

**Language/Version**: TypeScript 6.0.3 on Node 26 LTS; C# on .NET 10 (LTS)

**Primary Dependencies**: The stack of 001, with ASP.NET Core Identity, MailKit, NSec and TanStack Form added. Reasons are under [Dependencies](#dependencies).

**Storage**: PostgreSQL 18. Five main tables, in [data-model.md](./data-model.md).

**Testing**: Vitest, xUnit v3 with Testcontainers, Playwright with axe

**Target Platform**: Current desktop browsers; pages also work at 320 px

**Project Type**: Web application in a monorepo

**Performance Goals**: 95% of 50 simultaneous logins answered within 1 second; 95% of emails handed over within 30 seconds; page limits in [docs/performance.md](../../docs/performance.md)

**Constraints**: No answer reveals whether an address has an account, with the one exception in FR-011; forms work without JavaScript; no text for players in API code; WCAG 2.2 AA

**Scale/Scope**: Ten pages, nine endpoints, five emails, one API process

No open `NEEDS CLARIFICATION` items remain.

## Constitution Check

Checked before research and again after the design. No violations.

| Principle | Result | How the plan meets it |
|---|---|---|
| I. Spec First | Pass | The spec is clarified and approved. |
| II. Small, Tested Slices | Pass | Each user story is one slice. QA writes its tests from the spec and contracts first. |
| III. Clean Boundaries | Pass | Account rules are in the API. Components only show state and collect input. |
| IV. A Simulation We Can Verify | Not applicable | No simulation yet. |
| V. Performance Is a Feature | Pass | The hashing method was measured against SC-002. The page size check covers the new pages. |
| VI. The Server Protects Shared Data | Pass | Every API endpoint needs a session unless it is marked as public. Rules are on the request models, and the browser's rules are generated from them. No social login and no roles yet. |
| VII. Ready for Every Language and Player | Pass | Emails use the same translation files as pages. The API sends codes only. |
| VIII. Our Own Identity | Pass | Emails and pages take the product name, domain and support address from the settings. |
| Technology and Structure | Pass | Identity, secure cookies, TanStack Form and generated Zod rules, as listed. A session key in a header can follow for mobile apps. |

## Project Structure

### Documentation (this feature)

```text
specs/002-accounts/
├── spec.md
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/
│   ├── openapi.yaml       # endpoints
│   ├── errors.md          # new error codes
│   ├── web.md             # pages, cookie, headers and emails
│   └── configuration.md   # new settings
└── tasks.md               # written by /speckit-tasks
```

### Source Code (repository root)

```text
apps/api/
├── src/LightsOut.Api/
│   ├── Accounts/          # account model, sign-up, confirm, reset, account details
│   ├── Sessions/          # log in, log out, authentication handler
│   ├── Passwords/         # Argon2id, common passwords and their list
│   ├── Security/          # login lock, connection limits, security records
│   ├── Email/             # queue, sender, texts
│   ├── Cleanup/           # hourly deletion
│   └── Data/              # AppDbContext and the new migration
└── tests/                 # as in 001
apps/web/
├── messages/en.json       # texts of pages and emails
└── src/
    ├── app.html           # unchanged unless the policy blocks something
    ├── hooks.server.ts    # headers for every answer
    ├── lib/
    │   ├── server/        # API client for a request, session cookie, headers, return address
    │   └── forms.ts       # shared form behaviour
    └── routes/            # the pages in contracts/web.md
packages/ui/src/           # text field, password field, checkbox, form message
scripts/                   # WEB_URL, and Mailpit for the browser tests
tests/e2e/browser/         # acceptance tests
docs/decisions/            # 0004 sessions, 0005 password hashing
```

**Structure Decision**: The structure of 001, with API code grouped by feature. No new package or .NET project.

## Design

### Logging in

```mermaid
sequenceDiagram
  participant B as Browser
  participant W as Web server
  participant A as API
  participant D as PostgreSQL
  B->>W: POST /log-in (form)
  W->>W: Check that the form came from our own page
  W->>A: POST /api/v1/sessions (visitor's address)
  A->>A: Check the limit of this connection
  A->>D: Count the attempt for this email address
  alt Locked
    A-->>W: 429 login_locked
  else Not locked
    A->>A: Check the password, also for an unknown address
    A->>D: Save the session and a security record
    A-->>W: 204 with the session cookie
    W-->>B: Cookie, then the page they came from
  end
```

### Signing up and confirming

```mermaid
sequenceDiagram
  participant B as Browser
  participant A as API (through the web server)
  participant Q as Email service
  B->>A: Sign up
  A->>A: Check the fields and the name, hash the password
  alt New or unconfirmed address
    A->>A: Create or replace the account, old links stop working
    A->>Q: Confirmation email
  else Confirmed address
    A->>Q: "You already have an account"
  end
  A-->>B: The same answer in every case
  Q-->>B: Email with a link
  B->>A: Open the link: does it still work?
  B->>A: Submit the password
  A-->>B: Confirmed, go to log in
```

### Rules for the API

- **Private by default**: All endpoints are in one group that needs a session. Public ones are marked, and a test lists them, so a new endpoint cannot become public by accident. Unknown addresses still answer 404.
- **Same work for every address**: Sign-up always hashes the password. Requests for an email only add a job, and the email service finds out whether there is an account.
- **Display names**: The name is checked before the email address, except against the visitor's own unconfirmed sign-up. If two people take a name at the same moment, the database index decides and the second gets `taken`.
- **Limits of emails to one address**: Emails after a reset request have their own counter, and all other emails share one. Sign-up takes a place in the shared one, in one step with the check, before it changes anything, so that sign-ups at the same moment cannot pass together. For other requests, the email service takes the place once it knows that there is an email to send. A request that leads to no email does not count. When a limit is reached, the answer stays the same, nothing changes and earlier links keep working.
- **Newest link**: The email service saves the new link, sends the email, and marks the older links with the same purpose as replaced only when the mail provider has accepted it. If a try fails, it deletes the new link, and the older ones keep working. The next try starts again with a new link, so that the email that arrives last always has the one that works. A new sign-up replaces older links at once.
- **Password reset**: The API checks the rules for the new password, then the link, and only then hashes the password, so that requests without a valid link cost little. One transaction then sets the password, uses the link, ends all sessions and removes the lock. A refused password does not use up the link.
- **Reset for an unconfirmed account**: The email service sends "Finish signing up" with a link to `/sign-up`. It makes no reset link and does not change the account. This email counts as a reset email.
- **Error answers**: The error writer of 001 learns to use a code that an endpoint chose, and the new field `retryAfter`.
- **Time**: All code asks .NET's `TimeProvider` for the time, so that tests can move it forward by days.
- **Logs**: As in 001, without addresses, tokens or email addresses. An email that fails for good adds one line with the kind of email and the trace ID.

### Rules for the web app

- One helper makes the API client of a request. It adds the trace, the visitor's address and only the session cookie.
- One helper reads the session cookie from a login answer and sets it for the browser.
- The token of an email link is only in the page's address and in the body of the request to the API. The logs of 001 already leave addresses out.
- The version of the terms and privacy policy is written once in the web app and once in the API. If they differ, sign-up fails with `outdated`, and the sign-up test finds it.
- The terms and privacy policy are drafts. The privacy policy says that security records with IP addresses are kept for 90 days.

### Design work

The designer makes the pages in the Penpot file `lights-out` during each story, with all their states and texts, as in 001. Shared parts come first: text field, password field, checkbox, field error and form message. This plan gets the message tables when the designs are approved.

### Tests

| What | Where |
|---|---|
| Every scenario and edge case through the API | API acceptance tests, with a small SMTP receiver or Mailpit in a container |
| Same status and body for known and unknown addresses (SC-004) | API acceptance tests that compare whole answers |
| 50 logins at the same moment from 50 connections (SC-002) | API acceptance test |
| Emails within 30 seconds (SC-003) | API acceptance test |
| Pages, keyboard and axe (SC-005) | Browser tests, also without JavaScript |
| Headers on a page, a redirect, an unknown page, an unexpected error and the plain error page; no blocked content on any page (SC-007) | Browser tests, with a unit test for the last error page and for HTTPS |
| The first-time test with five people (SC-001) and the security review (SC-006) | People and the code reviewer, before merge |

- The browser tests' copy keeps the normal limits. Each test uses its own connection address and email addresses, so tests do not use up each other's limits.

## Dependencies

| Dependency | Why it is needed |
|---|---|
| `Microsoft.AspNetCore.Identity.EntityFrameworkCore` 10.0.16 | Accounts, as the constitution says; MIT |
| `NSec.Cryptography` 26.4.0 | Argon2id. .NET 10 has no own version, and its PBKDF2 is too slow for SC-002 at the advised strength; MIT, brings `libsodium` (ISC) |
| `MailKit` 5.2.0 | Sends email. Microsoft advises against its own class; MIT |
| `@tanstack/svelte-form` 1.33.6 | Checks in forms, as the constitution says; MIT |
| SecLists 2026.2, one file | The list of common passwords; MIT |

All are added to `docs/licences.md` before use.

## Risks

| Risk | Answer |
|---|---|
| A stranger can lock a player's login and ask for 3 reset emails an hour in their name, so that the player's own request sends nothing | Accepted. Those reset emails arrive in the player's inbox, and the newest link works for an hour. Sign-ups cannot use up reset emails, because these have their own limit. |
| Signing up with a taken display name and someone else's **unconfirmed** address succeeds if both belong together. It confirms a guess of both. | Accepted on 2026-12-25 as the exception in FR-011: it needs both values and works for at most 7 days. Without it, a player could not sign up again with the same name. |
| We wrote the session code ourselves | It is small, follows OWASP and has its own tests. The security review looks at it first. |
| TanStack Form with form actions is not documented | The sign-up form proves it first. The fallback is in [research.md](./research.md#10-forms). |
| New form code makes pages larger | `scripts/page-size.ts` checks them against 150 KB on every pull request. |
| The feature has 50 tasks, more than the usual 40 | Accepted on 2026-12-25: a person decided to keep it whole. |

## Complexity Tracking

No exceptions.
