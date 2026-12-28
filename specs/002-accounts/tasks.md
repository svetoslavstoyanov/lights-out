# Tasks: Accounts

**Input**: Design documents from `/specs/002-accounts/`

**Prerequisites**: [plan.md](./plan.md), [spec.md](./spec.md), [research.md](./research.md), [data-model.md](./data-model.md), [contracts/](./contracts/), [quickstart.md](./quickstart.md)

**Tests**: REQUIRED. QA writes the acceptance tests of each story before its build tasks. Every build task starts with a failing unit or integration test.

**Size**: 53 tasks, more than the usual 40. On 2026-12-25 a person decided to keep the feature whole. T051 to T053 were added on 2026-12-26 and belong to User Story 1.

## Format: `[ID] [Owner] [P?] [Story] Description`

- **[Owner]**: `[QA]`, `[DESIGN]` or `[DEV]`, the agent that does the task (see CLAUDE.md).
- **[P]**: Can run at the same time as the `[P]` tasks next to it.
- **[Story]**: The user story the task belongs to. US1 is sign-up, US2 is login, US3 is password reset.
- Data rules are not repeated here. A name such as `Account.email` means that field in [data-model.md](./data-model.md).

**Short paths**: `API/` is `apps/api/src/LightsOut.Api/`, `API tests/` is `apps/api/tests/LightsOut.Api.Tests/`, and `API acceptance/` is `apps/api/tests/LightsOut.Api.AcceptanceTests/`.

---

## Phase 1: Setup (Shared Infrastructure)

**Purpose**: Packages, settings and a test copy of the app that can receive email

- [X] T001 [DEV] Add the packages from the table "Dependencies" in plan.md, with exact versions, to `apps/api/Directory.Packages.props`, `API/LightsOut.Api.csproj` and `apps/web/package.json`, update the lock files, and add their rows to `docs/licences.md`, also for the SecLists file; `scripts/licences.test.ts` passes
- [X] T002 [DEV] Add every setting from `contracts/configuration.md`: `WEB_URL` in `scripts/settings.ts` and as `ORIGIN` in `scripts/start.ts`, the limits, `SMTP_URL`, `WEB_URL` and `TRUSTED_NETWORK` in `API/Settings/ApiSettings.cs`, and `WEB_URL` in `apps/web/src/env.ts`; test the defaults and wrong values, and update `.env.example` and `specs/001-project-setup/contracts/configuration.md`
- [X] T003 [DEV] Give the test mode in `scripts/start.ts` its own Mailpit on ports that Docker chooses (research.md 14), set `ADDRESS_HEADER` to `X-Forwarded-For` for its web servers, and pass the address of the mail page to Playwright in `scripts/test-e2e.ts`; the ports of existing checkouts stay the same

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: What every story needs

**⚠️ CRITICAL**: No user story work can begin until this phase is complete

- [X] T004 [QA] [P] Write the shared test support with one passing example each: a host with PostgreSQL, a Mailpit container, a clock that tests can move and a connection address for each client in `API acceptance/Support/`; reading emails and their links in `tests/e2e/support/mail.ts`; a new connection address for each browser test in `tests/e2e/support/connection.ts`
- [X] T005 [DEV] [P] Let endpoints choose an error code, and add `retryAfter` with the `Retry-After` header, in `API/Errors/`, following `contracts/errors.md`; field rules without a code still send `invalid`; add the new field to `specs/001-project-setup/contracts/errors.md`
- [X] T006 [DEV] [P] Write the password code in `API/Passwords/`: an Argon2id hasher for Identity with the settings from research.md 3 that names them in the stored text and asks for a new hash when they change, a limit on hashes that run at once, and the check against common passwords with the filtered list from research.md 13; write `docs/decisions/0005-password-hashing.md`
- [X] T020 [QA] Test FR-010, FR-020 and SC-003 before T008 and T009 build them, in `API acceptance/LimitTests.cs`: the default limits and changed ones for sign-ups and email requests, one connection that does not affect another, a faked `X-Forwarded-For`, 3 emails to one address and then the same answer without an email or a change, requests for an address without an account that do not use up its limit, 95% of emails handed over within 30 seconds, one `limitReached` for each limit in its window, and security records without passwords, links or typed addresses that are gone after 90 days; the tests fail until US1 adds the endpoints
- [X] T007 [DEV] Add Identity, the tables and a migration in `API/Accounts/`, `API/Security/` and `API/Data/`: `Account.displayName`, `Account.email`, `Account.passwordHash`, `Account.language`, `Account.emailConfirmed`, `Account.signedUpAt`, `Account.termsAcceptedAt`, `Account.termsVersion`, `Account.privacyVersion`, `EmailLink.accountId`, `EmailLink.purpose`, `EmailLink.tokenHash`, `EmailLink.createdAt`, `EmailLink.expiresAt`, `EmailLink.usedAt`, `EmailLink.replacedAt`, `LoginAttempts.emailHash`, `LoginAttempts.attempts`, `LoginAttempts.lockedUntil`, `SecurityRecord.type`, `SecurityRecord.at`, `SecurityRecord.ipAddress` and `SecurityRecord.accountId`, each as defined in `data-model.md`; integration tests show that the database itself refuses a second name or address in other upper and lower case
- [X] T008 [DEV] Write `API/Security/`: the visitor's address from `X-Forwarded-For`, accepted only from this computer and `TRUSTED_NETWORK`; the three connection limits with status 429 and `retryAfter`, where an IPv6 connection counts by its first 64 bits; and the writer of security records with the types of `SecurityRecord.type` in `data-model.md`, with `limitReached` as described there
- [X] T009 [DEV] Write `API/Email/`: the queue, the background service with three tries, sending with MailKit, and the two limits for each address with their `limitReached` records, as described under "Rules for the API" in plan.md; texts come from `apps/web/messages/*.json` with the keys `email_*`, in the language of the account, and values are put in only once so that a display name cannot add another value; a normal stop first sends what is waiting; no log line contains an address, name or token
- [X] T010 [DEV] Put all endpoints in one group in `API/Program.cs` that needs a session, with an authentication handler in `API/Sessions/` that accepts nobody until T037, so that a private endpoint answers `not_logged_in`; mark `getStatus` as public, and test in `API tests/` that the list of public endpoints is exactly the expected one and that an unknown address still answers 404
- [X] T011 [DEV] Write `apps/web/src/lib/server/api.ts`, which makes the API client of one request with the trace, the visitor's address and only the session cookie, use it in `apps/web/src/routes/status/+page.server.ts`, and add a message for every code in `contracts/errors.md` to `apps/web/src/lib/errors.ts` and `apps/web/messages/en.json`
- [X] T012 [DESIGN] Design the shared form parts in Penpot with all states: text field, password field that can show its text, checkbox, field error, and a message above a form; light mode at 1280 and 320 px, dark mode only where more than colours differ; add the page name and the look of each part to `specs/002-accounts/plan.md`
- [X] T013 [DESIGN] Build these parts with a test for each state in `packages/ui/src/`, with a label, hint and error that belong to the field for screen readers, and export them in `packages/ui/package.json`

**Checkpoint**: The database has the new tables, an email arrives in Mailpit in a test, and the form parts exist

---

## Phase 3: Browser Protection (FR-019)

**Goal**: Every page tells the browser what it may run and show

**Independent Test**: Open any page and an unknown address, and see the headers from `contracts/web.md` and no blocked content

> It has no user story in the spec, so its tasks have no story label. It comes before the new pages, so that each of them is built under these rules.

- [X] T014 [QA] Test FR-019 and SC-007 in `tests/e2e/browser/protection.spec.ts`: every header of `contracts/web.md` on a page, an unknown page and an unexpected error; a new nonce for each page; an added script does not run; another website cannot show the login address in a frame; and no page reports blocked content, with a list of pages that later stories extend
- [X] T015 [DEV] Set the content security policy in `apps/web/vite.config.ts`, and add the other headers in `apps/web/src/lib/server/headers.ts` and `apps/web/src/hooks.server.ts`; unit tests cover SvelteKit's plain error page, a redirect and `Strict-Transport-Security` with and without HTTPS
- [X] T016 [QA] Run all tests except the slow `verify:tooling`, open every page in the browser with the console visible, and turn each problem into a failing test in `tests/e2e/browser/protection.spec.ts`

**Checkpoint**: All existing pages work with the protection on

---

## Phase 4: User Story 1 - Sign up by email (Priority: P1) 🎯 MVP

**Goal**: A visitor creates an account and confirms the email address

**Independent Test**: Sign up with a new address, open the link in the received email, enter the password and see the account confirmed

### Design for User Story 1

- [X] T017 [DESIGN] [US1] Design in Penpot, with all texts and states: `/sign-up`, `/sign-up/sent`, `/confirm-email` (form, wrong password, locked, and each reason why a link fails), `/confirm-email/new`, `/log-in` after confirming, the layout of `/terms` and `/privacy`, the account link in the header and the new footer links; add the message tables, also for the two emails of this story, to `specs/002-accounts/plan.md`

### Acceptance tests for User Story 1 (REQUIRED)

> Write these before the code. Run them and confirm that they fail because the feature is missing.

- [X] T018 [QA] [P] [US1] Test `signUp` against `contracts/openapi.yaml` and `contracts/errors.md` in `API acceptance/SignUpTests.cs`: US1-AS1, AS3, AS5 and AS6, each field code, addresses in other upper and lower case, two people who take one name at the same moment, the stored terms versions, an email server that does not answer, and the same whole answer for a new, an unconfirmed and a confirmed address (SC-004)
- [X] T019 [QA] [P] [US1] Test `confirmEmail`, `requestConfirmationEmail` and `checkEmailLink` in `API acceptance/ConfirmEmailTests.cs`: US1-AS2, AS4 and AS7, a link that is used, replaced, expired after 24 hours or unknown, checking a link that does not use it, the lock after 5 wrong passwords, an older link that keeps working when the newer email cannot be sent, deletion 7 days after the latest sign-up, and the same whole answer to a request for a new link for known and unknown addresses (SC-004)
- [X] T051 [QA] [US1] Test the reserved name of FR-011 in `API acceptance/SignUpTests.cs`: after signing up with the address of a confirmed account, the name is taken for every other address and accepted again for the same one, a new sign-up with another name frees it, it ends 7 days after the latest sign-up, a sign-up over the limit for the address reserves nothing, and only one of several sign-ups at the same moment gets the name; each step gives the same answer as for an unconfirmed address
- [X] T021 [QA] [US1] Test US1-AS1 to AS7 in `tests/e2e/browser/us1-sign-up.spec.ts` with the texts of the Penpot design: with and without JavaScript, the email with product name, domain and support address, and `/terms` and `/privacy` without an account; change the tests of the base page in `tests/e2e/browser/us6-base-page.spec.ts` for the new links
- [X] T053 [QA] [US1] Test the separate limits of FR-010 in `API acceptance/LimitTests.cs`, and change the tests there that expect one shared limit: requests for a new confirmation link never use up the sign-ups of an address and the other way round, and a stranger who asks for new links and then signs up with a new name cannot tell a new, an unconfirmed and a confirmed address apart (FR-011)
- [X] T022 [QA] [US1] Test SC-005 and FR-017 for the pages of this story in `tests/e2e/browser/us1-accessibility.spec.ts`: axe, only the keyboard, focus and announcement after an error, 320 px, and every text and email in `en-XA`; test there how the form parts behave in a browser: showing a password and hiding it again when the form is sent, and while sending, a checkbox that Space and its label do not change and a form that Enter does not send twice; add the pages to the list in `tests/e2e/browser/protection.spec.ts`, and test there the headers of the redirect after signing up

### Build for User Story 1

- [X] T052 [DEV] [US1] Remove the code `email_not_confirmed` from `apps/web/src/lib/errors.ts` and its text from `apps/web/messages/`, because `contracts/errors.md` no longer has it (FR-011); the existing test in `apps/web/src/lib/errors.test.ts` fails before and passes after
- [X] T023 [DEV] [US1] Build `signUp` in `API/Accounts/`, with the rules of `Account.displayName`, `Account.email`, `Account.language`, `Account.signedUpAt`, `Account.termsVersion` and `Account.privacyVersion` as defined in `data-model.md` on the request model; it always hashes the password, replaces an unconfirmed account, reserves the name when the address has a confirmed account ("Reserved name" in `data-model.md`, with its migration), takes a place in the limit of sign-up emails for the address, which T023 separates from the limit for new confirmation links, before it changes anything, and leaves the email to T024
- [X] T024 [DEV] [US1] Build the email links in `API/Accounts/`, with `EmailLink.purpose`, `EmailLink.expiresAt`, `EmailLink.usedAt` and `EmailLink.replacedAt` as defined in `data-model.md`, then `checkEmailLink`, `requestConfirmationEmail` and the emails "Confirm your email address" and "You already have an account" with their texts in `apps/web/messages/en.json`; older links are replaced as described under "Newest link" in plan.md; two uses at the same moment succeed only once; a test that builds the web app shows that no `email_` text reaches the browser (research.md 7)
- [X] T025 [DEV] [US1] Build the login lock in `API/Security/` with the steps for `LoginAttempts.attempts` and `LoginAttempts.lockedUntil` as defined in `data-model.md`, and `confirmEmail` in `API/Accounts/`; checking the password takes time, so its transaction locks the account first and then the link, like a sign-up, and checks that both are unchanged; an integration test sends 20 wrong passwords at the same moment and only 5 are checked
- [X] T026 [DEV] [US1] Write the hourly cleanup in `API/Cleanup/` for everything under "Cleaning up" in `data-model.md` that exists so far
- [X] T027 [DEV] [US1] Run `vp run generate`, then write `apps/web/src/lib/legal.ts` with the versions of the terms and privacy policy, `apps/web/src/lib/forms.ts`, and the form action in `apps/web/src/routes/sign-up/`, which prove TanStack Form together with form actions, server errors and use without JavaScript (research.md 10); write the result there, and stop and ask a person if the fallback is needed
- [X] T028 [DEV] [US1] Write the loading and form actions of `/confirm-email` and `/confirm-email/new` in `apps/web/src/routes/confirm-email/`, with `no-store`, and a test that the token appears in no log line of the web server
- [X] T029 [DESIGN] [US1] Build the markup of `/sign-up`, `/sign-up/sent`, `/confirm-email`, `/confirm-email/new`, and of `/log-in` with only its message after confirming, in `apps/web/src/routes/`, with a test for each state
- [X] T030 [DEV] [US1] Write the drafts of the terms and privacy policy in `apps/web/messages/en.json`, marked as drafts, with the versions from `apps/web/src/lib/legal.ts`; the privacy policy names the stored data, the 90 days for security records with IP addresses, and both name the product, its domain and the support address (FR-018)
- [X] T031 [DESIGN] [US1] Build `/terms` and `/privacy`, and add the account link and footer links to `apps/web/src/routes/+layout.svelte`

### Check User Story 1

- [X] T032 [QA] [US1] Run all tests except the slow `verify:tooling`, list requirements of spec.md that are not met, not tested or unclear, and check steps 2, 3, 5, 6 and 11 of quickstart.md in the browser against the Penpot design; turn each bug into a failing test in `tests/e2e/browser/` or `API acceptance/`

**Checkpoint**: A visitor can sign up and confirm. With a person's agreement, open the draft pull request now (see CLAUDE.md), so that its checks run from here on.

---

## Phase 5: User Story 2 - Log in and out (Priority: P1)

**Goal**: A player logs in, sees the account page, stays logged in if they choose to, and logs out

**Independent Test**: Log in with a confirmed account, open the account page, reload it, log out and check that it is no longer available

### Design for User Story 2

- [X] T033 [DESIGN] [US2] Design in Penpot, with all texts and states: `/log-in` (form, wrong details or not confirmed with a link to `/confirm-email/new`, locked, too many requests, after confirming, and a link to `/sign-up`) and `/account` with the log out button; add the message table to `specs/002-accounts/plan.md`

### Acceptance tests for User Story 2 (REQUIRED)

- [X] T034 [QA] [P] [US2] Test `logIn`, `logOut` and `getAccount` in `API acceptance/SessionTests.cs`: logging in after confirming through the link (the end of US1-AS2), US2-AS1 to AS5 and AS8, the parts of the cookie from `contracts/web.md` with and without HTTPS, the end after 24 hours and after 14 days without activity but not before, a cookie that was copied before logging out, and two players who each get only their own data
- [X] T035 [QA] [P] [US2] Test the login lock and SC-002 in `API acceptance/LoginLockTests.cs`: the same whole answer for an address with and without an account, both for wrong details and while locked, and for an unconfirmed account with its right password, which counts towards the lock (US2-AS3, US2-AS7, SC-004), the end of the lock after 15 minutes, 31 attempts from one connection, and 50 logins at the same moment from 50 connections with 95% answered within 1 second
- [X] T036 [QA] [US2] Test US2-AS1 to AS8 in `tests/e2e/browser/us2-log-in.spec.ts`: with and without JavaScript, a second tab after logging out, also when it logs out again, a reopened browser with and without "Stay logged in", `next` with another website, `//` and `\`, no session key readable by a page script, a form sent from another website, axe, only the keyboard, and `en-XA`; add the pages to the list in `tests/e2e/browser/protection.spec.ts`

### Build for User Story 2

- [X] T037 [DEV] [US2] Add the session table, its migration and the lookup in the authentication handler from T010 in `API/Sessions/`, with `Session.keyHash`, `Session.accountId`, `Session.stayLoggedIn`, `Session.startedAt` and `Session.lastActivityAt` as defined in `data-model.md`; a request without a valid session answers `not_logged_in`; extend `API/Cleanup/` with ended sessions, and write `docs/decisions/0004-sessions.md`
- [X] T038 [DEV] [US2] Build `logIn` in `API/Sessions/` with the lock from T025: the same work for an unknown address, the same answer and a counted attempt for the right password of an unconfirmed account (FR-011), a new key for every login, an old session of the same browser ended, and a new hash when the hash settings changed
- [X] T039 [DEV] [US2] Build `logOut` in `API/Sessions/` and `getAccount` in `API/Accounts/`, then run `vp run generate`
- [X] T040 [DEV] [US2] Write `apps/web/src/lib/server/session.ts` (passes the session cookie on) and `apps/web/src/lib/server/return-address.ts` (accepts only addresses of this website), and the loading and form actions of `/log-in` and `/account` in `apps/web/src/routes/`, with `no-store`; logging out without a valid session follows `contracts/web.md`
- [X] T041 [DESIGN] [US2] Build the markup of `/log-in` and `/account` in `apps/web/src/routes/`, with a test for each state

### Check User Story 2

- [X] T042 [QA] [US2] Run all tests except the slow `verify:tooling`, list requirements of spec.md that are not met, not tested or unclear, and check steps 1, 4, 7, 8 and 9 of quickstart.md in the browser against the Penpot design; turn each bug into a failing test in `tests/e2e/browser/` or `API acceptance/`

**Checkpoint**: A player can sign up, confirm, log in and log out

---

## Phase 6: User Story 3 - Reset a password (Priority: P2)

**Goal**: A player who forgot the password sets a new one through an email

**Independent Test**: Ask for a reset, set a new password through the link and log in with it

### Design for User Story 3

- [X] T043 [DESIGN] [US3] Design in Penpot, with all texts and states: `/forgot-password`, `/reset-password` with each reason why a link fails, `/log-in` after a reset with its link to `/forgot-password`; add the message tables, also for the three emails of this story, to `specs/002-accounts/plan.md`

### Acceptance tests for User Story 3 (REQUIRED)

- [X] T044 [QA] [P] [US3] Test `requestPasswordResetEmail` and `resetPassword` in `API acceptance/PasswordResetTests.cs`: US3-AS1 to AS4, the same whole answer to a reset request for a confirmed, an unconfirmed and an unknown address (SC-004), a link that is used, replaced by a newer one, expired after 1 hour or unknown, a refused new password that does not use up the link, the end of the lock and of all sessions, 3 reset emails that sign-ups do not use up, and the notice that is always sent
- [X] T045 [QA] [US3] Test US3-AS1 to AS4 in `tests/e2e/browser/us3-reset.spec.ts`: with and without JavaScript, all three emails, axe, only the keyboard, and `en-XA`; add the pages to the list in `tests/e2e/browser/protection.spec.ts`

### Build for User Story 3

- [X] T046 [DEV] [US3] Build `requestPasswordResetEmail` and `resetPassword` in `API/Accounts/` as described under "Rules for the API" in plan.md, with the emails "Reset your password", "Finish signing up" and "Your password was changed" and their texts in `apps/web/messages/en.json`, then run `vp run generate`
- [X] T047 [DEV] [US3] Write the loading and form actions of `/forgot-password` and `/reset-password` in `apps/web/src/routes/`, with `no-store`
- [X] T048 [DESIGN] [US3] Build the markup of `/forgot-password` and `/reset-password`, and the new parts of `/log-in`, in `apps/web/src/routes/`, with a test for each state; also complete the text of `/privacy`: only pages that need a login count as activity, the note about login attempts of an unconfirmed account stays until the cleanup, and we store hashes of email links with their times

### Check User Story 3

- [X] T049 [QA] [US3] Run all tests except the slow `verify:tooling`, list requirements of spec.md that are not met, not tested or unclear, and check step 10 of quickstart.md in the browser against the Penpot design; turn each bug into a failing test in `tests/e2e/browser/` or `API acceptance/`

**Checkpoint**: All three stories work

---

## Phase 7: Polish & Cross-Cutting Concerns

- [X] T050 [QA] Make the full test run with `vp run verify`, go through all of quickstart.md, and check that every scenario, edge case and automatable success criterion of spec.md has a passing test

**After the tasks**, as in CLAUDE.md: the `code-reviewer` reviews the feature, with security first and the session code before everything else (SC-006). Five people try to sign up without help (SC-001). A person arranges that.

---

## Dependencies & Execution Order

```mermaid
flowchart LR
  P1[Phase 1: Setup] --> P2[Phase 2: Foundational]
  P1 --> P3[Phase 3: Browser protection]
  P2 --> U1[US1: Sign up]
  P3 -.->|better first| U1
  U1 --> U2[US2: Log in]
  U2 --> U3[US3: Reset]
  U3 --> P7[Phase 7: Polish]
```

- US2 needs US1 for confirmed accounts and the login lock. US3 needs the links of US1 and the sessions of US2.
- Phase 3 needs only `WEB_URL` from T002.
- Inside a story: design, acceptance tests, build, check. API acceptance tests may run alongside the design.
- In Phase 2: T020 needs T004 and comes before T008 and T009, whose behaviour it tests. It keeps its number, so that no other number changes. T007 needs T006. T008 needs T005, T007 and T020. T009 needs T008. T010 and T011 need T005. T013 needs T012.
- In US1: T052 comes before T021, so that the fast checks pass again. T023 to T026 run in this order. T027 needs T025, because it generates the client for all endpoints of this story, T028 needs T027, T029 needs T027 and T028, T030 needs T027, and T031 needs T030.
- In US2: T037 to T041 run in this order. In US3: T046 to T048 run in this order.

### At the same time

| When | Tasks |
|---|---|
| Phase 2, first | T004, T005 and T006, each in its own worktree |
| US1, alongside the design T017 | T018 and T019 |
| US2, alongside the design T033 | T034 and T035 |
| US3, alongside the design T043 | T044 |

---

## Implementation Strategy

1. Setup, Foundational and browser protection.
2. **MVP**: User Story 1. Stop, check it, and agree on the pull request.
3. User Story 2, which makes the account useful.
4. User Story 3, then the full run and the review.

Nothing is open to the public before 017 adds account deletion, so the order inside this feature does not affect real players.
