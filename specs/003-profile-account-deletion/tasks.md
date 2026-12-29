# Tasks: Profile and Account Deletion

**Input**: Design documents from `/specs/003-profile-account-deletion/`

**Prerequisites**: [plan.md](./plan.md), [spec.md](./spec.md), [research.md](./research.md), [data-model.md](./data-model.md), [contracts/](./contracts/), [quickstart.md](./quickstart.md)

**Tests**: REQUIRED. QA writes the acceptance tests of each story before its build tasks. Every build task starts with a failing unit or integration test.

**Size**: 35 tasks.

## Format: `[ID] [Owner] [P?] [Story] Description`

- **[Owner]**: `[QA]`, `[DESIGN]` or `[DEV]`, the agent that does the task (see CLAUDE.md).
- **[P]**: Can run at the same time as the `[P]` tasks next to it.
- **[Story]**: The user story the task belongs to. US1 is deleting an account, US2 is changing a password, US3 is changing a display name.
- Data rules are not repeated here. A name such as `DeletedAccounts.deletedAt` means that field in [data-model.md](./data-model.md). Where a task says "002", the field or rule is in `specs/002-accounts/`.

**Short paths**: `API/` is `apps/api/src/LightsOut.Api/`, `API tests/` is `apps/api/tests/LightsOut.Api.Tests/`, and `API acceptance/` is `apps/api/tests/LightsOut.Api.AcceptanceTests/`.

---

## Phase 1: Setup (Shared Infrastructure)

No tasks. There is no new package, project or folder of the structure. The one new setting belongs to US3.

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: Test support that every story needs. The shared product code comes with US1, as plan.md says under "Order of the stories".

- [X] T001 [QA] Add shared test support with one passing example each: a confirmed player who is logged in, also in two sessions and with "Stay logged in", in `API acceptance/Support/AccountRequests.cs`, and the same for the browser in `tests/e2e/support/accounts.ts`

**Checkpoint**: A test can start with a logged-in player

---

## Phase 3: User Story 1 - Delete an account (Priority: P1) 🎯 MVP

**Goal**: A player permanently deletes their account and personal data

**Independent Test**: Delete an account, then check that login fails and that the email address and display name can be used for a new sign-up

### Design for User Story 1

- [X] T002 [DESIGN] [US1] Design in the Penpot file `lights-out`, with all texts and states from the table under "Design work" in plan.md: `/account/delete` with its button that deletes, `/account-deleted`, and the link to deletion on `/account`; add the message tables, also for the email "Your account was deleted", to `specs/003-profile-account-deletion/plan.md`

### Acceptance tests for User Story 1 (REQUIRED)

> Write these before the code. Run them and confirm that they fail because the feature is missing.

- [X] T003 [QA] [P] [US1] Test `deleteAccount` against `contracts/openapi.yaml` and `contracts/errors.md` in `API acceptance/AccountDeletionTests.cs`: US1-AS2 to AS5; the order of the checks; the login lock and the connection limit (FR-002); old sessions, the old password and old email links; a second deletion from another session; a new sign-up with the address and the name, with the email limits still counting and a held name released (FR-008); another player's account untouched and no access without a session (SC-003); the records of FR-010; and the final email, also when the email limit is used up (FR-014) and when the mail server fails at first
- [X] T004 [QA] [P] [US1] Test what is left after a deletion in `API acceptance/DeletedDataTests.cs`: once the final email and an email that already waited at the deletion are done, no column of any table (the list of tables comes from the database) and no log line has the address, name or password hash (SC-002); security records stay without the account and are gone after 90 days (FR-009); the row in `DeletedAccounts` is gone after 30 days (FR-007)
- [X] T005 [QA] [US1] Test US1-AS1 to AS5 and their edge cases in `tests/e2e/browser/account-deletion.spec.ts` with the texts of the Penpot design: with and without JavaScript, the lock message with the player still logged in, a second tab, a session that ended while the form was open, the message when the deletion fails, a form sent from another website, `/account-deleted` without a session, and the email with product name and support address but no link and no display name
- [X] T006 [QA] [US1] Test SC-004 and FR-013 for the pages of this story in `tests/e2e/browser/account-deletion-accessibility.spec.ts`: axe, only the keyboard, focus and announcement after an error, 320 px, and every text and email in `en-XA`; add the pages to the list in `tests/e2e/browser/protection.spec.ts`; test the statements and the new version of the privacy policy under "Privacy policy" in `contracts/web.md`, and change the tests of 002 that expect the old version

### Build for User Story 1

- [X] T007 [DEV] [P] [US1] Add the table of deleted accounts and its migration in `API/Data/`, with `DeletedAccounts.accountId` and `DeletedAccounts.deletedAt` as defined in `data-model.md`; extend `API/Cleanup/CleanupService.cs` to delete its rows after 30 days and to skip security records that are locked (research.md 4), with integration tests in `API tests/Cleanup/`
- [X] T008 [DEV] [P] [US1] Add a `FOR UPDATE` lock of an account by ID beside `LockAccountAsync` in `API/Accounts/AccountLock.cs`, and let logout in `API/Sessions/` take `FOR KEY SHARE` before it deletes its session, as under "Locks" in `data-model.md`; an integration test in `API tests/Sessions/LogOutTests.cs` holds the account locked
- [X] T009 [DEV] [P] [US1] Let `EmailSender` in `API/Email/` take an address and a language instead of an `Account`, find the account of the password notice by ID, and add the email "Your account was deleted" with its texts in `apps/web/messages/en.json`, without any email limit and tried three times with its address in memory (research.md 6, `contracts/web.md`)
- [X] T010 [DESIGN] [P] [US1] If no existing look fits the button that deletes (plan.md, "Design work"), add one from the existing tokens to `packages/ui/src/button.svelte` with its tests in `packages/ui/src/button.test.ts`; otherwise report that none is needed
- [X] T011 [DEV] [US1] Write the check of the current password as one class in `API/Accounts/` with the steps of research.md 1, using `LoginAttempts.attempts` and `LoginAttempts.lockedUntil` (002); integration tests cover a hash that changes during the check, a lock that starts, its records, and attempts cleared by the right password
- [X] T012 [DEV] [US1] Build `deleteAccount` (`POST /api/v1/account-deletions`) in `API/Accounts/` as in `contracts/openapi.yaml`, `contracts/errors.md` and research.md 3, with the connection limit for logins and the record type `accountDeleted` of `SecurityRecord.type` in `data-model.md`; it removes the cookie, does not stop when the browser hangs up and queues the final email after the commit; integration tests show that an error in the last step changes nothing and sends nothing, and hold one side open for login, logout, reset, sign-up, cleanup and a second deletion, which leaves no row in `LoginAttempts` (research.md 1 and 4); then run `vp run generate`
- [X] T013 [DEV] [US1] Add an integration test in `API tests/Accounts/` that restores a deleted account and removes it again with the statement in `contracts/restore.md`, write `docs/decisions/0006-account-deletion.md` (deletion and restores), and add the logout lock to `docs/decisions/0004-sessions.md`
- [X] T014 [DEV] [US1] Move the loading of the account into one helper for private pages in `apps/web/src/lib/server/`, use it in `apps/web/src/routes/account/+page.server.ts`, and let `apps/web/src/routes/log-in/` show its account message for every address below `/account`, with tests (plan.md, "Rules for the web app")
- [X] T015 [DEV] [US1] Write the loading and form action of `/account/delete` in `apps/web/src/routes/account/delete/`, and whatever `/account-deleted` needs to be public in `apps/web/src/routes/account-deleted/`, as in `contracts/web.md`, with `no-store`, the field and error messages in `apps/web/src/lib/errors.ts` and `apps/web/messages/en.json`, and tests; then run `vp run generate`
- [X] T016 [DESIGN] [US1] Build the markup of `/account/delete` and `/account-deleted`, and the link on `apps/web/src/routes/account/+page.svelte`, with a test for each state
- [X] T017 [DEV] [US1] Change the privacy policy in `apps/web/messages/en.json` as under "Privacy policy" in `contracts/web.md` (FR-012), including the texts about sessions, records and rights that are no longer true, with a new version in `apps/web/src/lib/legal.ts` and `API/Accounts/LegalVersions.cs`; then run `vp run generate`

### Check User Story 1

- [X] T018 [QA] [US1] Run all tests except the slow `verify:tooling`, list requirements of spec.md that are not met, not tested or unclear, and check step 1 (only the deletion link; the others come with US2 and US3) and steps 7 to 11 of quickstart.md and "Look into the database" (step 8 on `/account/delete`) in the browser against the Penpot design; turn each bug into a failing test in `tests/e2e/browser/` or `API acceptance/`

**Checkpoint**: A player can delete the account. With a person's agreement, open the draft pull request now (see CLAUDE.md).

---

## Phase 4: User Story 2 - Change a password (Priority: P2)

**Goal**: A logged-in player sets a new password

**Independent Test**: Change the password, log out, and check that only the new one works

### Design for User Story 2

- [X] T019 [DESIGN] [US2] Design in Penpot, with all texts and states: `/account/password`, its link on `/account` and the message there after a change; add the message table, also with the new wording of "Your password was changed", to `specs/003-profile-account-deletion/plan.md`

### Acceptance tests for User Story 2 (REQUIRED)

- [X] T020 [QA] [US2] Test `changePassword` in `API acceptance/PasswordChangeTests.cs`: US2-AS1 to AS3; each field code and the order of the checks in `contracts/errors.md`; the login lock and connection limit; a new key with the same "Stay logged in" choice, a copied old cookie and all other sessions ended; an unused reset link; the same password again; the records of FR-010; the notice, also when the email limit is used up (FR-014) and when the mail server fails at first; no session and another player's account (SC-003); and change the test of the notice text in `API acceptance/PasswordResetTests.cs`
- [X] T021 [QA] [US2] Test US2-AS1 to AS3 in `tests/e2e/browser/password-change.spec.ts`: with and without JavaScript, two browsers, the lock message, a session that ended while the form was open, a form sent from another website, axe, only the keyboard, 320 px and `en-XA`; the sentences of the privacy policy about sessions, records and limits (FR-012); add the page to the list in `tests/e2e/browser/protection.spec.ts`

### Build for User Story 2

- [X] T022 [DEV] [US2] Build `changePassword` (`POST /api/v1/password-changes`) in `API/Accounts/` with the check from T011, the steps under "Password" in `data-model.md` (`Account.passwordHash`, `Session.stayLoggedIn` and `EmailLink.usedAt` of 002, `SecurityRecord.type`) and a way in `API/Sessions/SessionStore.cs` to replace all sessions by one (research.md 2); `newPassword` has the same attributes as in `SignUpRequest` and `ResetPasswordRequest`, with a test that compares the three in the OpenAPI document; change the wording of the notice in `apps/web/messages/en.json`; integration tests hold one side open for logout, reset and deletion; add the password change to the sentences of the privacy policy about sessions, records and limits (FR-012); then run `vp run generate`
- [X] T023 [DEV] [US2] Write the loading and form action of `/account/password` in `apps/web/src/routes/account/password/`, and `?done=password` in `apps/web/src/routes/account/+page.server.ts`, with `no-store`, the messages for `currentPassword` and `newPassword` in `apps/web/src/lib/errors.ts` and tests; then run `vp run generate`
- [X] T024 [DESIGN] [US2] Build the markup of `/account/password` with the hidden email address for password managers, and the link and message on `apps/web/src/routes/account/+page.svelte`, with a test for each state

### Check User Story 2

- [X] T025 [QA] [US2] Run all tests except the slow `verify:tooling`, list requirements of spec.md that are not met, not tested or unclear, and check steps 5, 6 and 8 of quickstart.md (step 8 on `/account/password`) in the browser against the Penpot design; turn each bug into a failing test in `tests/e2e/browser/` or `API acceptance/`
- [X] T036 [DEV] Start the time limit of the status check in `API/Status/DatabaseCheck.cs` before the first use of the database is prepared, because that work counts for the 3 seconds of 001 (US2-AS2) and the answer took 3.65 s under load
- [X] T037 [DEV] Find out why the login speed test (SC-002 of 002) failed once on GitHub in the clean clone, and let the tests that measure time run without the other API test project beside them if that is the cause (`scripts/test-api.ts`); the limits of the tests stay the same. Result: the two projects do not overlap at the measurement, so `scripts/test-api.ts` stays. The likely cause is another tooling test that builds on the same computer, see T038
- [X] T038 [DEV] Run the tooling test "verify passes on a clean clone" with no other tooling test beside it (`scripts/verify.ts`, a tag in `tests/e2e/tooling/us3-workflow.spec.ts`), because it measures times; the three jobs still run every tooling test once, and a failure in the clone shows the message of the failed test

**Checkpoint**: A player can change the password

---

## Phase 5: User Story 3 - Change a display name (Priority: P2)

**Goal**: A logged-in player changes the name that the game shows

**Independent Test**: Change the name, log out, log in again and check that the new name is shown

### Design for User Story 3

- [X] T026 [DESIGN] [US3] Design in Penpot, with all texts and states: `/account/display-name`, its link on `/account` and the message there after a change; add the message table to `specs/003-profile-account-deletion/plan.md`

### Acceptance tests for User Story 3 (REQUIRED)

- [X] T027 [QA] [P] [US3] Test `changeDisplayName` in `API acceptance/DisplayNameTests.cs`: US3-AS1 to AS4; each field code; a name of another account or reserved through another address, and the one reserved through the own address; only other upper and lower case, and no change at all; two players who take one name at the same moment; the limit of 10, where refused attempts count and the default can be changed; the records of FR-010 without names; and no session and another player's account (SC-003)
- [X] T028 [QA] [US3] Test US3-AS1 to AS4 in `tests/e2e/browser/display-name.spec.ts`: with and without JavaScript, the typed value stays, the new name everywhere a name is shown, the message over the limit, a session that ended while the form was open, a form sent from another website, axe, only the keyboard, 320 px and `en-XA`; add the page to the list in `tests/e2e/browser/protection.spec.ts`

### Build for User Story 3

- [X] T029 [DEV] [P] [US3] Add the setting `LIMIT_NAME_CHANGES` to `scripts/settings.ts`, `API/Settings/ApiSettings.cs`, `.env.example` and `specs/001-project-setup/contracts/configuration.md`, and build the limit for each account in `API/Security/`: metadata on an endpoint and a middleware after the session check, with `limitReached` and the account (`contracts/configuration.md`, research.md 7); test the defaults and wrong values
- [X] T039 [DEV] Let the counters of all limits in `API/Security/` forget their entries by time, not only with the next request, so that an account ID or an address stays in memory for about an hour at most, as the privacy policy and `data-model.md` say
- [X] T030 [DEV] [P] [US3] Move the lock on a name and the check of both tables from `API/Accounts/SignUps.cs` into a class that sign-up and name change share (research.md 8), with integration tests; the behaviour of the sign-up does not change
- [X] T031 [DEV] [US3] Build `changeDisplayName` (`POST /api/v1/display-name-changes`) in `API/Accounts/` with the limit from T029 and the class from T030, following `Account.displayName` (002) and "Display name" and "Locks" in `data-model.md`, with the record type `displayNameChanged` of `SecurityRecord.type`; locking the name before the account; a test compares the rules of `displayName` with `SignUpRequest` in the OpenAPI document; integration tests show that 10 invalid names lead to 429 for a valid one, and hold one side open for sign-up and deletion; add the name change to the sentences of the privacy policy about records and limits, and that the account ID in this limit stays in memory for up to an hour after a deletion (FR-012); then run `vp run generate`
- [X] T032 [DEV] [US3] Write the loading and form action of `/account/display-name` in `apps/web/src/routes/account/display-name/`, which passes the name on unchecked, and `?done=name` in `apps/web/src/routes/account/+page.server.ts`, with `no-store` and tests; then run `vp run generate`
- [X] T033 [DESIGN] [US3] Build the markup of `/account/display-name`, and the link and message on `apps/web/src/routes/account/+page.svelte`, with a test for each state

### Check User Story 3

- [X] T034 [QA] [US3] Run all tests except the slow `verify:tooling`, list requirements of spec.md that are not met, not tested or unclear, and check steps 2 to 4 of quickstart.md in the browser against the Penpot design; turn each bug into a failing test in `tests/e2e/browser/` or `API acceptance/`
- [X] T040 [DEV] Correct the comments that the review found: `Logins` in `API/Security/ConnectionLimits.cs` and the notice in `API/Email/EmailKind.cs`, and say in `API/Accounts/PasswordChanges.cs` why the new password is hashed before the current one is checked

**Checkpoint**: All three stories work

---

## Phase 6: Polish & Cross-Cutting Concerns

- [ ] T035 [QA] Make the full test run with `vp run verify`, go through all of quickstart.md, and check that every scenario, edge case and automatable success criterion of spec.md has a passing test; add one that the web server's log has no address or display name after a deletion (SC-002)

**After the tasks**, as in CLAUDE.md: the `code-reviewer` reviews the feature, with security first (SC-005). Five people try the three tasks without help (SC-001). A person arranges that.

---

## Dependencies & Execution Order

```mermaid
flowchart LR
  F[Phase 2: Test support] --> U1[US1: Delete]
  U1 --> U2[US2: Password]
  U1 --> U3[US3: Display name]
  U2 --> P[Phase 6: Polish]
  U3 --> P
```

- US2 needs the password check, the locks, the page helper and the email sender of US1. US3 needs the locks and the page helper. US2 and US3 do not need each other. They run in priority order, because both change `/account` and `en.json`.
- Inside a story: design, acceptance tests, build, check. API acceptance tests may run alongside the design, except T020, which needs the new wording of the notice from T019.
- In US1: T007 to T010 come first. T010 needs T002. T011 needs T008. T012 needs T007, T009 and T011. T013 to T015 run after T012, in this order. T016 needs T010 and T015, and T017 comes after T016.
- In US2: T022 to T024 run in this order.
- In US3: T031 needs T029 and T030. T031 to T033 run in this order.

### At the same time

| When | Tasks |
|---|---|
| US1, alongside the design T002 | T003 and T004, each in its own worktree |
| US1, first build step | T007, T008, T009 and T010 |
| US3, alongside the design T026 | T027 |
| US3, first build step | T029 and T030 |

---

## Implementation Strategy

1. The test support, then **MVP**: User Story 1. Stop, check it, and agree on the pull request.
2. User Story 2, which reuses the password check.
3. User Story 3, then the full run and the review.

Each story adds its own link to `/account`, so the app is complete after any of them.

---

## Notes

- Every task has an owner, and every story has acceptance tests.
- The agent that finds a problem reports it; the owner fixes it as a new task.
- Commit after each task or logical group.
- Before the first real player signs up, the deployment spec must do what `contracts/restore.md` says.
