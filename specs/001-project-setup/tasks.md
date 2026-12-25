# Tasks: Project Setup

**Input**: Design documents from `/specs/001-project-setup/`

**Prerequisites**: [plan.md](./plan.md), [spec.md](./spec.md), [research.md](./research.md), [data-model.md](./data-model.md), [contracts/](./contracts/), [quickstart.md](./quickstart.md)

**Tests**: REQUIRED. QA writes the acceptance tests of each story before its build tasks. Every build task starts with a failing unit or integration test.

## Format: `[ID] [Owner] [P?] [Story] Description`

- **[Owner]**: `[QA]`, `[DESIGN]` or `[DEV]`, the agent that does the task (see CLAUDE.md).
- **[P]**: Can run at the same time as the `[P]` tasks next to it. No task before T021 has it, because parallel worktrees need the install command first.
- **[Story]**: The user story the task belongs to.

Tests of commands and tooling live in `tests/e2e/tooling/`, tests of pages in `tests/e2e/browser/`, and page tests that stop a service in `tests/e2e/outage/`. Playwright runs them as three projects.

---

## Phase 1: Setup (Shared Infrastructure)

**Purpose**: An empty but working workspace with locked versions

- [X] T001 [DEV] Create the workspace in `package.json` (version `0.1.0`), `pnpm-workspace.yaml`, `.node-version` and `vite.config.ts` with exact versions from plan.md, commit `pnpm-lock.yaml`, and add build output, `.instance.env` and test reports to `.gitignore`
- [X] T002 [DEV] Create the SvelteKit app in `apps/web/` with `vp create svelte`, using `adapter-node` and TypeScript 6.0.3 (research.md 2 and 3); remove the template's demo pages
- [X] T003 [DEV] Try `vp check` on one badly formatted and one faulty `.svelte` file, then set format and lint rules in `vite.config.ts` and `eslint.config.js`; add Prettier for `.svelte` files only if formatting is missing, and write the result in `specs/001-project-setup/research.md` section 2
- [X] T004 [DEV] Create the API solution in `apps/api/` with `LightsOut.slnx`, `global.json`, `Directory.Build.props` (warnings as errors, NuGet lock files), `Directory.Packages.props`, `.config/dotnet-tools.json`, `src/LightsOut.Api/` and the empty test projects `tests/LightsOut.Api.Tests/` and `tests/LightsOut.Api.AcceptanceTests/`

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: What every story needs

**⚠️ CRITICAL**: No user story work can begin until this phase is complete

- [X] T005 [DEV] Add package scripts `format`, `test:unit`, `test:api`, `test:e2e` and `verify:fast` to `package.json`, with one passing unit test in `apps/web/src/lib/` and one in `apps/api/tests/LightsOut.Api.Tests/`
- [X] T006 [QA] Set up Playwright in `tests/e2e/` with the projects `tooling`, `browser` and `outage` (tests that stop services, one at a time and only after `browser` has finished), an axe helper for WCAG 2.0, 2.1 and 2.2 A and AA in `tests/e2e/support/accessibility.ts`, a helper that makes a temporary clone in `tests/e2e/support/clone.ts`, and one passing example
- [X] T007 [DEV] Set up Paraglide in `apps/web/project.inlang/` and `apps/web/messages/en.json`, with a unit-tested generator for `apps/web/messages/en-XA.json` in `scripts/test-language.ts`
- [X] T008 [QA] Test US6-AS1 in `tests/e2e/browser/us6-colour.spec.ts`: a changed main colour in a copy of `packages/tokens/tokens.json` changes every component that uses it, and both fonts load from the app itself; it is written before T009 and T010, can run once T026 exists, and passes when User Story 6 is done
- [X] T009 [DESIGN] Create `packages/tokens/tokens.json` with colours for light and dark mode, spacing, corners and type sizes, plus a unit-tested script `packages/tokens/build.ts` that makes `packages/tokens/tokens.css`; the main colour is `color.light.primary` and `color.dark.primary` as `#rrggbb`, and no other token repeats its value unless it is derived from it; copy the values to Penpot
- [X] T010 [DESIGN] Set up shadcn-svelte and Tailwind 4 in `packages/ui/` on the tokens, add Exo 2 and Sofia Sans from their Fontsource packages with digits of equal width for numbers, and record both licences in `docs/licences.md`

**Checkpoint**: Both apps build, and each test runner has a passing example

---

## Phase 3: User Story 1 - Start the project (Priority: P1) 🎯 MVP

**Goal**: One command installs everything and one starts it, with clear messages when something is missing

**Independent Test**: On a computer with only the listed tools, follow the README and open the running app

### Acceptance tests for User Story 1 (REQUIRED)

> No design task: this story has no new screen. Write these tests before the code and confirm that they fail because the commands are missing.

- [X] T011 [QA] [US1] Give every clone from `tests/e2e/support/clone.ts` its own free `INSTANCE_PORT_BASE` between 10000 and 19990, then test US1-AS1 (install and start from a temporary clone, start again in under 60 seconds) and US1-AS2 (a changed page and a changed API answer appear without a restart) in `tests/e2e/tooling/us1-start.spec.ts`
- [X] T012 [QA] [US1] Test US1-AS3 and the port edge case against every row of "When something is wrong" in `contracts/configuration.md`, including that no setting's value is printed, in `tests/e2e/tooling/us1-messages.spec.ts`
- [X] T013 [QA] [US1] Test US1-AS4 in `tests/e2e/tooling/us1-database.spec.ts`: a hand-made table survives stop and start, `db:reset --yes` removes it, and a refused question changes nothing
- [X] T014 [QA] [US1] Test FR-012 in `tests/e2e/tooling/us1-mail.spec.ts`: a message sent to `SMTP_PORT` with Node built-ins arrives in the Mailpit from `compose.yaml`, which has no onward delivery configured
- [X] T015 [QA] [US1] Test FR-007 in `tests/e2e/tooling/us1-product.spec.ts`: a changed `PRODUCT_NAME` appears on the base page, and no source, message or generated file in `apps/` and `packages/` contains the text `Lights Out`, `lights-out.party` or the support address
- [X] T016 [QA] [US1] Test US5-AS5 and FR-022 in `tests/e2e/tooling/us5-worktrees.spec.ts`, before the code for separate copies: two worktrees install, start and run a browser test at the same time, and resetting one database leaves the other unchanged, also between two plain clones

### Build for User Story 1

- [X] T017 [DEV] [US1] Write `.env.example` with every shared setting, and settings loading with the order and checks from `contracts/configuration.md` in `scripts/settings.ts`, with unit tests
- [X] T018 [DEV] [US1] Write `scripts/instance.ts`, which chooses this checkout's names and ports and writes `.instance.env`, with unit tests for the main checkout, a second clone, a worktree, `INSTANCE_PORT_BASE`, a used port or block and an existing file
- [X] T019 [DEV] [US1] Add PostgreSQL 18.7 (volume at `/var/lib/postgresql`) and Mailpit 1.35.1 to `compose.yaml`, with health checks, ports on `127.0.0.1` only and names from the settings
- [X] T020 [DEV] [US1] Write `scripts/setup.ts` using only Node built-ins: check tools and versions, install pnpm packages with the locked versions, NuGet packages, .NET tools and the Playwright browser, and create missing settings files; a missing `gh` gives only a warning, because only agents and pull requests need it
- [X] T021 [DEV] [US1] Fill in "Install everything" in the command table of `CLAUDE.md`, and prove that `node scripts/setup.ts` works in a new git worktree without manual steps; `[P]` tasks may run in parallel from here
- [X] T022 [DEV] [US1] Add the `DbContext` and an empty first migration in `apps/api/src/LightsOut.Api/Data/`, and the commands `db:add`, `db:apply` and `db:reset` in `scripts/database.ts`, with an integration test on a real PostgreSQL
- [X] T023 [DEV] [US1] Bind and check the API's settings at startup in `apps/api/src/LightsOut.Api/Settings/`, skipping required settings while the OpenAPI file is built, with unit tests for both cases
- [X] T024 [DEV] [US1] Declare the web app's settings with Zod rules in `apps/web/src/env.ts`, and show the configured product name on the base page through `apps/web/messages/en.json`
- [X] T025 [DEV] [US1] Write `scripts/start.ts` and the `start` and `stop` commands: check tools, settings and ports, start Compose, apply migrations, then run `dotnet watch` and Vite with `/api` forwarded; Ctrl+C stops both apps on every system
- [X] T026 [DEV] [US1] Add a `--test` mode to `scripts/start.ts` that runs production builds on the `TEST_*` ports with its own Compose project, plus a second web server on `TEST_OFFLINE_WEB_PORT` whose API address has nothing listening and whose `ENABLE_TEST_LANGUAGE` is false; `test:e2e` starts this mode when `browser` or `outage` tests are chosen, passes the ports from `.instance.env` to Playwright and stops it afterwards; it is ready when `/` answers 200, because `/status` arrives only with T043
- [X] T027 [DEV] [US1] Write the tools, setup and command sections of `README.md`, and fill in the finished commands in `CLAUDE.md`

### Check User Story 1

- [X] T028 [QA] [US1] Run all tests and quickstart.md sections 1, 3 and 4, following only `README.md`; turn each bug into a failing test in `tests/e2e/tooling/`

### Fix what T028 found

> T028 is ticked when these are fixed and a full test run shows it. New tasks take the next free number, so the numbers of planned tasks never change.

- [X] T081 [DEV] [US1] Keep the running web app working while the unit tests or `verify:fast` run (US1-AS2), so that `tests/e2e/tooling/us1-while-running.spec.ts` passes
- [X] T082 [DEV] [US1] Treat a port that is taken on `::1` as in use during setup and start, in `scripts/instance.ts` with unit tests, so that `tests/e2e/tooling/us1-ports.spec.ts` passes
- [X] T083 [DEV] [US1] Make `db:reset` replace the database storage, and name the settings, the file and both ways out when the database refuses the login, as in `contracts/configuration.md`, so that `tests/e2e/tooling/us1-login.spec.ts` passes; add the way out to `README.md`
- [X] T084 [DEV] [US1] Stop quietly on Ctrl+C during the start checks in `scripts/start.ts`, so that `tests/e2e/tooling/us1-interrupt.spec.ts` passes
- [X] T085 [QA] [US1] Give the last test in `tests/e2e/tooling/us1-login.spec.ts` a way to leave the shared clone with its first login, and write failing tests for T086: browser tests after a changed login, and a `$` in `POSTGRES_PASSWORD` that no command prints
- [X] T086 [DEV] [US1] Start the test mode with a new, empty database each time in `scripts/start.ts`, and stop Compose from reading `.env` by itself in `scripts/services.ts`, so that the tests from T085 pass

**Checkpoint**: The project starts from a fresh copy, and agents can work in parallel worktrees

---

## Phase 4: User Story 2 - See every part work together (Priority: P1)

**Goal**: A status page that shows the API, database and version through every layer

**Independent Test**: Open the status page, stop the database, and see the status change

### Design for User Story 2

- [X] T029 [DESIGN] [US2] Design the status page in Penpot with the three states from `data-model.md`, loading, the refresh control, light and dark mode, small and large screens, and all visible text; record the page name in `specs/001-project-setup/plan.md`

### Acceptance tests for User Story 2 (REQUIRED)

- [X] T030 [QA] [P] [US2] Test `GET /api/v1/status` against `contracts/openapi.yaml` in `apps/api/tests/LightsOut.Api.AcceptanceTests/StatusTests.cs`: working, database stopped (200, answered in under 3 seconds), `no-store`, and no connection details in the answer
- [X] T031 [QA] [US2] Test US2-AS1 and AS3 in `tests/e2e/browser/us2-status.spec.ts` (working with a version, and the page with no API) and US2-AS2 in `tests/e2e/outage/us2-database.spec.ts` (database stopped, refreshed, started again), using the names from the Penpot design
- [X] T032 [QA] [US2] Test SC-006 in both colour modes, and refreshing with only a keyboard, in `tests/e2e/browser/us2-accessibility.spec.ts`; check the state with a stopped database in `tests/e2e/outage/us2-database.spec.ts`
- [X] T033 [QA] [US2] Test FR-011 in `tests/e2e/browser/us2-language.spec.ts`: every text changes in `en-XA`, and the second web server, where `ENABLE_TEST_LANGUAGE` is false, refuses it
- [X] T034 [QA] [US2] Test FR-013 in `tests/e2e/browser/us2-logs.spec.ts`: one request has the same trace ID in the web and API logs, and a made-up password, token and cookie appear in neither
- [X] T035 [QA] [US2] Test US4-AS1 and SC-005 in `tests/e2e/tooling/us4-generate.spec.ts`, before the generator is built: after a renamed field, the generated types, rules and functions change and the type check fails; a second run changes nothing

### Build for User Story 2

- [X] T036 [DEV] [US2] Build the status endpoint in `apps/api/src/LightsOut.Api/Status/` with the fields `Status report.api`, `Status report.database`, `Status report.version` and `Status report.checkedAt` as defined in `data-model.md`; integration tests cover a stopped and a slow database
- [X] T037 [DEV] [US2] Write JSON logs with method, route, status, duration and trace ID in `apps/api/src/LightsOut.Api/Logging/`, reading `traceparent`, with an integration test that no header, body or query string is logged
- [X] T038 [DEV] [US2] Make the API build write `apps/api/openapi/v1.json`, and generate types, Zod rules and functions into `packages/api-client/src/generated/` with Hey API; combine this with the token and test language scripts in `scripts/generate.ts` as `vp run generate`
- [X] T039 [DEV] [US2] Write the fetch setup in `packages/api-client/src/index.ts`: a new client for each call to its factory, with base URL, headers and a time limit passed in, with unit tests
- [X] T040 [DESIGN] [P] [US2] Build the status components with a test for each state in `packages/ui/src/status/`, taking all data and text through props; numbers use the class `font-number`, control borders use `input`, and the focus ring uses the full `ring` colour
- [X] T041 [DEV] [P] [US2] Handle language, a new trace ID and JSON logs for each request in `apps/web/src/hooks.server.ts` and `apps/web/src/lib/server/`, with unit tests; the player language list in `apps/web/src/lib/languages.ts` is made from the locales in `apps/web/project.inlang/settings.json` without `en-XA`, so a new language is listed in one place; a refused `en-XA` also clears the language cookie
- [X] T042 [DEV] [US2] Load the report with a 3 second limit in `apps/web/src/routes/status/+page.server.ts`, and turn every failure into the "Service unavailable" state from `data-model.md`, with unit tests; during development, also print an unexpected error in full from `apps/web/src/hooks.server.ts`
- [X] T043 [DESIGN] [US2] Build the page from the Penpot design in `apps/web/src/routes/status/+page.svelte`, with its text in `apps/web/messages/en.json` and changed states announced to screen readers

### Check User Story 2

- [X] T044 [QA] [US2] Run all tests and quickstart.md section 2, and compare the page with the Penpot design in the browser; turn each bug into a failing test in `tests/e2e/browser/`

### Fix what T044 found

> T044 is ticked when this is fixed.

- [X] T087 [DESIGN] [US2] Give the part names, states, version and time in `packages/ui/src/status/` the font weights of the Penpot design, so that `tests/e2e/browser/us2-design.spec.ts` passes

**Checkpoint**: One small report travels from the database to the browser

---

## Phase 5: User Story 3 - Check every change automatically (Priority: P1)

**Goal**: The same checks run locally and on every pull request, and a failed one blocks merging

**Independent Test**: Open one pull request for each kind of problem and see the matching check fail

### Acceptance tests for User Story 3 (REQUIRED)

- [X] T045 [QA] [US3] Test US3-AS2 and SC-004 in `tests/e2e/tooling/us3-problems.spec.ts`: in a temporary clone, add each problem from quickstart.md section 5 except outdated generated code (T055), and see the matching `verify:*` command fail and name the file
- [X] T046 [QA] [US3] Test US3-AS1 and AS3 in `tests/e2e/tooling/us3-workflow.spec.ts`: checks pass on a clean clone, and every job in `.github/workflows/checks.yml` calls a command that `verify` also runs, except `platforms` and `release-source`; also test that `scripts/release-source.ts` accepts only `develop` as the source of a pull request into `main` (FR-015)
- [X] T047 [QA] [US3] Test the edge case of two database changes in `tests/e2e/tooling/us3-migrations.spec.ts`: two branches that change the model end in a git conflict or a failed check
- [X] T088 [QA] [US3] Change `tests/e2e/tooling/us3-workflow.spec.ts` and `us3-problems.spec.ts` to the eight jobs of plan.md, with the new job `tooling` in three parts

### Build for User Story 3

- [X] T048 [DEV] [US3] Write `scripts/verify.ts` with the commands `verify`, `verify:web`, `verify:api`, `verify:browser`, `verify:tooling`, `verify:generated` and `verify:secrets`; run independent parts at the same time, show every failure, include `has-pending-model-changes`, and run Gitleaks 8.30.1 from its container
- [X] T049 [DEV] [P] [US3] Check the page download limits from plan.md on the production build in `scripts/page-size.ts`, with unit tests, as part of `verify:web`
- [X] T050 [DEV] [P] [US3] Add lint rules in `vite.config.ts` that allow imports between packages only through their public exports, and a unit test in `scripts/boundaries.test.ts` that proves a wrong import is caught
- [X] T051 [DEV] [US3] Write `.github/workflows/checks.yml` with the eight jobs from plan.md, including the branch check in `scripts/release-source.ts`, actions pinned to a commit, read-only permissions, caches and uploaded reports for failed tests; the job `tooling` runs in three parts, and `browser` is followed by `outage`
- [X] T089 [QA] [US3] Make `andRestore` in `tests/e2e/support/verify.ts` work when no branch is checked out, as in GitHub's pull request jobs, and prove it with the tooling tests in such a checkout
- [X] T090 [QA] [US3] Remove the temporary clones and stop their containers when the browser or tooling tests are ended with Ctrl+C, in `tests/e2e/support/`
- [X] T091 [DEV] [US3] Give the browser and tooling tests the 30 seconds of `scripts/verify.ts` to clean up after Ctrl+C instead of 3, in `scripts/test-e2e.ts`
- [X] T092 [QA] [US3] Make the test that every tooling test runs once independent of the number of helper tests, in `tests/e2e/tooling/`; today a sixteenth helper test breaks it
- [ ] T052 [DEV] [US3] Once a person agrees to push, open the feature's draft pull request into `develop` and fix `.github/workflows/checks.yml` until every job passes and the run takes under 10 minutes
- [ ] T053 [DEV] [US3] After every job has passed once, add the jobs as required checks and require up-to-date branches in the GitHub ruleset "protect main and develop"; a person confirms the change first, and the final rules are recorded in `docs/decisions/0003-merge-rules.md`

### Check User Story 3

- [ ] T054 [QA] [US3] With a person's agreement, open the draft pull requests from quickstart.md section 5, confirm that the named job fails and merging is blocked (US3-AS4), then close them; record the results in `specs/001-project-setup/quickstart.md`

**Checkpoint**: A broken change cannot be merged

---

## Phase 6: User Story 4 - Keep the API and web app in step (Priority: P2)

**Goal**: A changed API model reaches the web app through generated code, and errors have one format. The generator itself comes from User Story 2, with its test T035.

**Independent Test**: Rename a field in the status response and see the web app's type check fail until it is updated

### Acceptance tests for User Story 4 (REQUIRED)

> No design task: this story has no new screen.

- [X] T055 [QA] [US4] Test US4-AS2 in `tests/e2e/tooling/us4-outdated.spec.ts`: outdated generated code fails `verify:generated`, and the message contains `vp run generate`
- [X] T056 [QA] [US4] Test US4-AS3 against `contracts/errors.md` in `apps/api/tests/LightsOut.Api.AcceptanceTests/ErrorTests.cs`: unknown address, wrong method, unreadable body, invalid fields and an unexpected failure, using endpoints that exist only in the test host

### Build for User Story 4

- [X] T057 [DEV] [US4] Build the shared error format in `apps/api/src/LightsOut.Api/Errors/` with the fields `API error.status`, `API error.code`, `API error.traceId` and `API error.errors` as defined in `data-model.md`; integration tests prove that no `title`, `detail` or exception text is sent in any environment
- [X] T058 [DEV] [US4] Declare the error answer on the status endpoint in `apps/api/src/LightsOut.Api/Status/`, and add a test in `apps/api/tests/LightsOut.Api.Tests/` that every endpoint declares its error answers; run `vp run generate`
- [X] T094 [DEV] [US4] Log an unavailable database without the exception's message, as plan.md says, in `apps/api/src/LightsOut.Api/Status/DatabaseCheck.cs`
- [X] T059 [DEV] [P] [US4] Turn every failure into the one error type from `contracts/errors.md` in `packages/api-client/src/errors.ts`, with unit tests for each row of its last table; a success answer without content, which the generated client passes on unchecked, is a failure too
- [X] T060 [DEV] [P] [US4] Fail `verify:generated` on any difference, including a generated file that was never committed, and name the command to run, in `scripts/verify.ts`; it then writes into folders that `web` reads, so `verify` may no longer run these two at the same time
- [X] T061 [DEV] [US4] Add a translated message for every error code and a general one in `apps/web/src/lib/errors.ts` and `apps/web/messages/en.json`; a unit test fails when a code has no message

### Check User Story 4

- [X] T093 [QA] [US4] Extend `tests/e2e/tooling/us4-outdated.spec.ts` to outdated design values, an outdated test language and a generated file that was never committed; test the added rules of `contracts/errors.md` in `ErrorTests.cs`
- [X] T062 [QA] [US4] Run all tests and quickstart.md section 6; turn each bug into a failing test in `tests/e2e/tooling/`

**Checkpoint**: The API and web app cannot drift apart unnoticed

---

## Phase 7: User Story 5 - Let AI agents follow the rules (Priority: P2)

**Goal**: Agents know the commands and rules, and can work side by side. Separate copies come from User Story 1, with their test T016.

**Independent Test**: In a new Claude Code session, ask how to run the tests and which rules apply to the API client, and get correct answers

### Acceptance tests for User Story 5 (REQUIRED)

> No design task: this story has no screen.

- [X] T063 [QA] [P] [US5] Test US5-AS1 to AS4 in `tests/e2e/tooling/us5-agents.spec.ts`: `CLAUDE.md` links to the constitution and roadmap, every command in its table exists, the reviewer has no editing tool, the browser and Penpot tools in `.mcp.json` are configured without secrets and GitHub is reached through `gh`, every task in `specs/*/tasks.md` has an owner and story tests come before build tasks, and the skills' commit and licence are recorded
- [X] T064 [QA] [P] [US5] Test the hooks in `tests/e2e/tooling/us5-hooks.spec.ts` by sending them sample input: an edited file is formatted, and failing fast checks stop a session from finishing without causing an endless loop

### Build for User Story 5

- [X] T065 [DEV] [US5] Write the hooks `.claude/hooks/format-file.ts` and `.claude/hooks/fast-checks.ts`, and add them with a deny rule for `packages/api-client/src/generated/` to `.claude/settings.json`; a person approves the settings change
- [X] T066 [DEV] [US5] Complete the command table and remove the outdated Feature 001 notes in `CLAUDE.md`
- [X] T067 [DEV] [US5] Explain Spec Kit, the agents and parallel worktrees with the real commands in `README.md`

### Check User Story 5

- [X] T068 [QA] [US5] Run all tests and quickstart.md sections 7 and 8, including the questions in a new Claude Code session; turn each bug into a failing test in `tests/e2e/tooling/`

**Checkpoint**: Several agents can work at once without disturbing each other

---

## Phase 8: User Story 6 - Start from a shared look (Priority: P3)

**Goal**: Pages are built from shared components, colours, spacing and fonts

**Independent Test**: Change the main colour in one place and see it change in the app

### Design for User Story 6

- [X] T069 [DESIGN] [US6] Design the base page in Penpot with header, content, footer and error page (unknown page, unexpected error, and a lost connection to the web app, with a way to try again), plus the button, link, message and card with all their states, in light and dark mode; record the page name in `specs/001-project-setup/plan.md`

### Acceptance tests for User Story 6 (REQUIRED)

- [X] T070 [QA] [US6] Test US6-AS2 in `tests/e2e/browser/us6-base-page.spec.ts`: no accessibility errors in light and dark mode, keyboard use with visible focus, a small screen without sideways scrolling, the configured support address shown, and the translated error page when a refresh of the status page cannot reach the web app

### Build for User Story 6

- [X] T071 [DESIGN] [P] [US6] Build the button, link, message and card with a test for each state in `packages/ui/src/`, and use them in the status components
- [X] T073 [DEV] [P] [US6] Provide the product name, support address and version to the layout as public settings in `apps/web/src/routes/+layout.ts`, and give the error page the trace ID and the code of a lost connection in `apps/web/src/hooks.server.ts` and `apps/web/src/hooks.client.ts`, with unit tests in the same folders; try first that a lost connection then reaches the app's own error page
- [X] T072 [DESIGN] [P] [US6] Build the base layout and error page in `apps/web/src/routes/+layout.svelte` and `apps/web/src/routes/+error.svelte`, following the system's colour mode, and add an own browser icon in `apps/web/static/`, with text in `apps/web/messages/en.json`
- [X] T074 [DEV] [P] [US6] Add a check to `scripts/verify.ts` that finds colours written directly in `.svelte` files of `packages/ui/` and `apps/web/`, with a unit test

### Check User Story 6

- [X] T075 [QA] [US6] Run all tests except the slow `verify:tooling`, which runs in full once in Phase 9, and quickstart.md section 9, and compare the pages with the Penpot design; turn each bug into a failing test in `tests/e2e/browser/`
- [X] T096 [DESIGN] [US6] Draw the reference of an unexpected error in `apps/web/src/routes/+error.svelte` with weight 500, as in the Penpot design; QA's test in `tests/e2e/browser/us6-base-page.spec.ts` already fails for it

**Checkpoint**: Feature 002 can build its pages from finished parts

---

## Phase 9: Polish & Cross-Cutting Concerns

**Purpose**: Finish what affects several stories

- [X] T076 [DEV] [P] Move the limits and reference laptop from plan.md to `docs/performance.md`
- [X] T077 [DEV] [P] Record the decisions on separate checkouts and TypeScript 6 in `docs/decisions/0001-checkout-settings.md` and `docs/decisions/0002-typescript-6.md`
- [X] T078 [DEV] [P] Check the licence of every direct dependency and container, and record them in `docs/licences.md`; serve the licence texts of both fonts from the app, because they must be distributed with the fonts
- [X] T095 [DEV] [P] Serve one file, `apps/web/static/licences/third-party.txt`, with the copyright and licence of all code that the browser receives, such as Svelte, SvelteKit, Paraglide, Lucide and shadcn-svelte, with a test that finds a missing one; T072 links to it from the footer
- [X] T097 [DEV] [P] Add the ignored folder `.tmp/` for temporary notes, logs and screenshots, which no check reads, and `vp run clean` in `scripts/clean.ts`, which can only empty that folder, with unit tests in `scripts/clean.test.ts`; name both in `CLAUDE.md`, `README.md` and `contracts/commands.md`
- [X] T079 [DEV] Make `spec.md`, `contracts/openapi.yaml` and the diagrams in `specs/001-project-setup/` match the finished code
- [ ] T080 [QA] Do a full test run, go through all of `specs/001-project-setup/quickstart.md`, and measure page memory on the reference laptop; list which parts of SC-007 still need a person on Windows and macOS
- [X] T098 [DEV] [P] Show the fixed text "Something went wrong" instead of "Error" on SvelteKit's own plain page, which appears only when not even the layout can be shown, in `apps/web/src/lib/errors.ts` with a unit test; the user decided that this text needs no translation
- [X] T099 [QA] Give each agent in `.claude/agents/` a list of only the tools it needs (FR-019): QA first writes the failing test in `tests/e2e/tooling/us5-agents.spec.ts`, then the main session changes the agent files as the user approved
- [X] T100 [QA] Divide the tests of `verify:tooling` evenly over its three parts, because all of `us3-problems.spec.ts` runs in the second one and could pass the limit of 10 minutes (SC-003)

After T080, the main session asks `code-reviewer` for a review. Its findings become new tasks for their owners.

### Findings of the review

- [X] T101 [DEV] Give the unit tests time limits that a slow computer can keep, in the command `test:unit` of `package.json` and `scripts/start.test.ts`, because they are part of required checks
- [X] T102 [DEV] Lock the images of PostgreSQL and Mailpit by digest in `compose.yaml` and the API tests (FR-005), as Gitleaks already is, and say in `contracts/configuration.md` and `docs/decisions/0001-checkout-settings.md` that a copied folder needs a new `.instance.env`
- [X] T103 [DEV] Remove unit tests that repeat others: `StartupTests.cs`, two cases of `ApiErrorTests.cs`, and the cases of `scripts/release-source.test.ts` that the acceptance tests have
- [X] T104 [QA] [P] Let only one process win when two find the same abandoned lock in `tests/e2e/support/lock.ts`

---

## Dependencies & Execution Order

```mermaid
flowchart LR
  S[Setup] --> F[Foundational] --> U1[US1 Start]
  U1 --> U2[US2 Status page]
  U2 --> U3[US3 Checks]
  U3 --> U4[US4 In step]
  U3 --> U5[US5 Agents]
  U2 --> U6[US6 Shared look]
  U4 --> P[Polish]
  U5 --> P
  U6 --> P
```

- Three tests come earlier than their story, because the code they cover does too: T008 (US6), T016 (US5) and T035 (US4).
- US2 needs the start command and test mode from US1.
- US3 checks the code from US1 and US2. US4 extends its `verify:generated` command.
- US4, US5 and US6 do not need each other. They still run in order by default, because T060 and T074 both change `scripts/verify.ts`.
- T052 to T054 need a person's agreement and access to GitHub. The rest of the work can continue while they wait.
- The `outage` tests wait for `browser`, where T008's tests fail until User Story 6 is done. Until then, also run them with `--project=outage --no-deps`.

### Within Each User Story

- Design → acceptance tests → build → check
- Acceptance tests exist and fail before any build task of that story starts
- Inside each build task, a failing unit or integration test comes first

### Parallel Opportunities

| Story | Can run at the same time |
|---|---|
| US1 | None, because the install command is still being built |
| US2 | T030 alongside the design T029; then T040 and T041 |
| US3 | T049 and T050 |
| US4 | T059 and T060 |
| US5 | T063 and T064 |
| US6 | T071 and T073; then T072 and T074 |
| Polish | T076, T077 and T078 |

Example for US2, each agent in its own worktree:

```text
developer: T041 language, trace ID and logs in apps/web/src/hooks.server.ts
designer:  T040 status components in packages/ui/src/status/
```

---

## Implementation Strategy

1. **MVP**: finish Setup, Foundational and User Story 1, then stop and check that the project starts from a fresh copy.
2. Add User Story 2 to prove the whole chain, then User Story 3 so that every later change is checked.
3. Add User Stories 4, 5 and 6 one at a time, each checked on its own.
4. Finish with Polish, QA's full run and the code review.

## Notes

- Commit after each task or logical group.
- The agent that finds a problem reports it; the owner fixes it as a new task.
- If a task shows that the spec or plan is wrong, stop and report it before changing the code.
