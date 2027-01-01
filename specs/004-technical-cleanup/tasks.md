# Tasks: Technical Cleanup

**Input**: Design documents from `/specs/004-technical-cleanup/`

**Tests**: as the amended constitution asks (T001): each rule once. No behaviour changes, so the existing acceptance tests are the proof. New tests are only for what is new: the checks and the structure rules.

**Design**: no screen changes, so there are no Penpot tasks.

**Paths**: `API` is `apps/api/src/LightsOut.Api`, `API-TESTS` is `apps/api/tests`.

## Phase 1: New rules

- [X] T001 [DEV] Apply `contracts/constitution-amendment.md` to `.specify/memory/constitution.md`, version 2.0.0. The human approved this change of the constitution on 2027-01-01.
- [X] T002 [DEV] Update `.specify/templates/overrides/tasks-template.md`, `.claude/agents/*.md` and `CLAUDE.md` to the new way of testing and of validation.

---

## Phase 2: User Story 1 - Fast checks (Priority: P1) 🎯 MVP

**Goal**: checks under 10 minutes, and nothing about running without JavaScript.

**Independent Test**: the duration of the checks on the pull request.

### Acceptance tests for User Story 1

- [X] T003 [QA] [US1] Change the workflow tests to `contracts/checks.md`: two browser parts, tooling steps that run only for covered files or into `main`, in `tests/e2e/tooling/us3-workflow.spec.ts`. They fail.
- [X] T004 [QA] [US1] First list the security and data protection rules of 001 to 003 with their tests in `specs/004-technical-cleanup/security-coverage.md` (FR-015). Then remove every test that turns JavaScript off from `tests/e2e/browser/`. Where one is the only check of a security rule (redirects after logout, reset, deletion, password and name change; secrets never in an address, FR-004), replace it with a test that runs with JavaScript. Add a page test in `apps/web/src/` that every form sends by POST (FR-004). List what was removed in `specs/004-technical-cleanup/dropped-tests.md`.

### Build for User Story 1

- [X] T005 [DEV] [US1] Remove the no-JavaScript promises from `specs/002-accounts/contracts/web.md` and `specs/003-profile-account-deletion/contracts/web.md`. Forms still send by POST.
- [X] T006 [DEV] [US1] Split the browser job and add the file condition to the tooling steps in `.github/workflows/checks.yml` and, if needed, `scripts/verify.ts` with its tests.
- [X] T007 [DEV] [US1] Update `docs/performance.md`, `docs/decisions/0003-merge-rules.md` (new check names) and `specs/001-project-setup/plan.md`.

### Check User Story 1

- [X] T008 [QA] [US1] Run all checks, including the tooling tests, and report the durations, also without the `tooling` jobs (SC-001).

**Checkpoint**: with the human's permission, push and open the draft pull request. The ruleset "protect main and develop" then requires `browser (1)` and `browser (2)`. Read the durations on GitHub.

---

## Phase 3: User Story 2 - A structured API (Priority: P2)

**Goal**: controllers, services, repositories and interfaces in feature folders, with FluentValidation. Same behaviour.

**Independent Test**: the API acceptance tests pass with no change to their files.

These tasks run one at a time. Unit tests move with their code. Give DEV tasks of this story to `developer` with `model: opus`.

### Acceptance tests for User Story 2

- [X] T009 [QA] [US2] Before any move, add API tests for what controllers can change by accident and no test covers yet (FR-014): headers and cookies, log contents, unreadable body, wrong content type, missing body, number sent as text, order of validation and the two kinds of limits, private by default. Also the same answer time for a sign-up and for a new confirmation link, which `security-coverage.md` lists without a test. In `API-TESTS/LightsOut.Api.AcceptanceTests/`. They pass today.
- [X] T030 [QA] [US2] After T011, add one failing API test for each of the two bugs that FR-007 names: an unknown charset answers `unsupported_media_type` on every endpoint with a body, and an undocumented `purpose` (a number, a number as text, two names joined) answers `bad_request`. In `API-TESTS/LightsOut.Api.AcceptanceTests/EndpointTests.cs`. T012 fixes the first, T016 the second.

### Build for User Story 2

- [X] T010 [DEV] [US2] Structure tests for rules 1 to 4 of `contracts/structure.md` with ArchUnitNET in `API-TESTS/LightsOut.Api.Tests/Architecture/`. Skipped until T019.
- [X] T011 [DEV] [US2] Move the technical code to `API/Common/` (Cleanup, Email, Errors, Logging, OpenApi, Passwords, Security, Settings). Files and namespaces change, and each feature's cleanup moves to that feature, as `contracts/structure.md` says. Where it needs a feature, follow the last paragraph of `contracts/structure.md`.
- [X] T012 [DEV] [US2] Add controller support in `API/Program.cs` with what `plan.md` lists: `bad_request` for unreadable bodies, no implicit required, JSON options, field names in `ApiErrorWriter`, private by default.
- [X] T013 [DEV] [US2] Add the FluentValidation package, the shared asynchronous validation filter and the marker attributes for required and email in `API/Common/Validation/`.
- [X] T014 [DEV] [US2] Move Status to `API/Features/Status/` as a controller. This is the first pattern the other features follow.
- [X] T015 [DEV] [US2] Move Sessions to `API/Features/Sessions/`: controller, services, repositories, interfaces, validators, the login lock and the cleanup of sessions and login attempts.
- [X] T016 [DEV] [US2] Move sign-up, confirmation, reset and the current account to `API/Features/Accounts/`, the same way.
- [X] T017 [DEV] [US2] Move name change, password change and deletion to `API/Features/Accounts/`. Transactions and lock order stay.
- [X] T018 [DEV] [US2] Make the limits work on controller actions, and remove the Minimal API code and .NET's `AddValidation`.
- [X] T019 [DEV] [US2] Turn on the structure tests and fix what they find. Only here may `API-TESTS/LightsOut.Api.Tests/Architecture/` be changed, to remove the skip.
- [X] T020 [DEV] [US2] Regenerate the API client (`vp run generate`) and write the lost lengths and patterns by hand once in `apps/web/src/lib/rules.ts`, for the `rules.ts` files under `apps/web/src/routes/` and `apps/web/src/lib/server/email-links.ts`, with the same error codes.
- [X] T021 [DEV] [US2] Record the decision in `docs/decisions/0007-api-structure.md` and update paths in `CLAUDE.md`.

### Check User Story 2

- [X] T022 [QA] [US2] Run all checks except `verify:tooling`. Compare the published description with `develop`: only lengths and patterns may differ. Check the forms' messages in the browser.

**Checkpoint**: push, and fix failed checks.

---

## Phase 4: User Story 3 - Only tests that earn their place (Priority: P3)

**Goal**: far fewer test lines (half is the aim, SC-003), with every security, data protection and permission rule still tested.

**Independent Test**: FR-008 to FR-011, and the line count.

Each task writes what it removed to `dropped-tests.md`, with the spec the case came from. Before any task removes a security, data protection or permission test, it names the covering test in `security-coverage.md` (FR-015). T023 to T025 write their lists and coverage changes in their reports, and the main session adds them to both files.

### Acceptance tests for User Story 3 (trimmed, none added)

- [X] T023 [QA] [P] [US3] Trim the API acceptance tests in `API-TESTS/LightsOut.Api.AcceptanceTests/`: each rule once. Keep `security-coverage.md` current (FR-015).
- [X] T024 [QA] [P] [US3] Trim `tests/e2e/browser/`: main path and main error of each user story, one accessibility check of each page, and the security rules that only a browser can show. Add the missing tests that a form sent from another website is refused: sign-up, confirm, new link, ask for a reset, reset (see `security-coverage.md`).

### Build for User Story 3 (unit tests, trimmed)

- [X] T025 [DEV] [P] [US3] Trim the unit tests in `API-TESTS/LightsOut.Api.Tests/` and `apps/web/src/`: remove what an API or browser test already proves (FR-008, FR-009). Rename or remove the page tests and comments that still speak of working without JavaScript.

### Check User Story 3

- [X] T026 [QA] [US3] Trim `tests/e2e/tooling/` to one test of each command and hook. Make `tests/e2e/support/workflow.ts` as small as its tests allow.
- [X] T027 [QA] [US3] Check SC-004: every rule in `security-coverage.md` still has its test. Add what is missing. Report the line count for SC-003.

**Checkpoint**: push, and read the durations on GitHub.

---

## Phase 5: Polish

- [ ] T028 [DEV] Update `docs/roadmap.md`: this is 004, the visual identity 005, and later features move down two numbers. Add a note that a later spec collects the "out of scope" items and `dropped-tests.md`.
- [ ] T029 [QA] Full `vp run verify`, and a browser check that no page or message changed.

Then the `code-reviewer` review, fixes, and the human's merge.

## Dependencies

- Phase 1 first, then the stories in order: US1 makes the later ones faster, and US3 needs US2 to be finished.
- `[P]`: only T023 to T025.
- Smallest useful result: phases 1 and 2.
