---

description: "Lights Out task list template (project override of Spec Kit's tasks template)"
---

# Tasks: [FEATURE NAME]

**Input**: Design documents from `/specs/[###-feature-name]/`

**Prerequisites**: plan.md (required), spec.md (required for user stories), research.md, data-model.md, contracts/

**Tests**: REQUIRED. The constitution (principle II) requires automated tests for every feature, with each rule tested once. API tests check what a caller of the API gets. Unit tests cover only what an API test cannot reach or would be slow to cover. Browser tests cover the main path and main error of each user story, plus one accessibility check of each page. Edge cases may be left out and listed for later, except those about security, data protection or permissions. QA writes acceptance tests before the code they test. Never leave test tasks out.

**Size**: About 30 to 40 tasks. With more than 40, stop and suggest how to split the feature; a person decides.

**Organization**: Tasks are grouped by user story, so each story can be built, tested and shown on its own.

## Format: `[ID] [Owner] [P?] [Story] Description`

- **[Owner]**: REQUIRED on every task: `[QA]`, `[DESIGN]` or `[DEV]`. It names the agent that does the task (see CLAUDE.md).
- **[P]**: Can run in parallel with the other `[P]` tasks next to it (different files, no dependencies). Penpot design tasks are never `[P]` with each other.
- **[Story]**: Which user story the task belongs to (US1, US2, ...). Setup, Foundational and Polish tasks have no story label.
- Include exact file paths in descriptions.

## Path Conventions

Use the structure in the constitution and plan.md:

- `apps/api/` .NET API, with its unit, integration and API acceptance tests as named in plan.md
- `apps/web/` SvelteKit app, translations in `apps/web/messages/`
- `packages/ui/`, `packages/tokens/`, `packages/engine/` designer-owned packages
- `packages/sim/`, `packages/api-client/` developer-owned packages (`api-client` is generated)
- `tests/e2e/` Playwright browser and accessibility acceptance tests

<!--
  ============================================================================
  IMPORTANT: The tasks below are SAMPLE TASKS for illustration purposes only.

  /speckit-tasks MUST replace them with real tasks from spec.md, plan.md,
  data-model.md and contracts/, following this order inside each user story:

  1. Design     [DESIGN] Penpot screens with their visible text and every state.
                Skip for stories without UI. Small UI changes may skip Penpot.
                Light mode at a large and a small size is enough. Dark mode only
                where more than the colours differ. Reuse the shared parts.
  2. Tests      [QA] Automated acceptance tests that fail because the feature is
                missing: API tests from contracts/ ([P], may run alongside the
                design), then browser and accessibility tests from the spec and
                the Penpot design. Levels as in "Tests" above. ALWAYS present.
  3. Build      [DEV] and [DESIGN] tasks ordered by what depends on what, not
                split into backend and frontend phases. A failing test comes
                first, at the level "Tests" above asks for.
  4. Check      [QA] Run all tests except the slow `verify:tooling`, compare the
                story with the requirements in spec.md, and check it in the
                browser against the Penpot design. When the
                story changes commands, hooks or the workflow, also run the
                tooling tests of that part. Every bug becomes a failing
                automated test, then a fix task for the owner.

  The full `vp run verify`, with the slow tests, runs once at the end of the
  feature. After a fix, run the failed tests again.

  DO NOT keep these sample tasks in the generated tasks.md file.
  ============================================================================
-->

## Phase 1: Setup (Shared Infrastructure)

**Purpose**: Project initialization and basic structure

- [ ] T001 [DEV] Create the folders this feature needs, per plan.md
- [ ] T002 [DEV] [P] Configure linting and formatting for [part]

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: Infrastructure that MUST be complete before any user story can start

**⚠️ CRITICAL**: No user story work can begin until this phase is complete

- [ ] T003 [DEV] Set up [database migrations / error format / configuration] in apps/api/[path]
- [ ] T004 [DESIGN] [P] Add the design tokens the stories need in packages/tokens/[path]
- [ ] T005 [QA] [P] Set up the test projects and one passing example per test kind in tests/e2e/[path]

**Checkpoint**: Foundation ready, user stories can begin

---

## Phase 3: User Story 1 - [Title] (Priority: P1) 🎯 MVP

**Goal**: [What this story delivers]

**Independent Test**: [How to verify this story works on its own]

### Design for User Story 1

- [ ] T006 [DESIGN] [US1] Design the [screen] in Penpot with all states (loading, empty, error, success, disabled) and its visible text

### Acceptance tests for User Story 1 (REQUIRED)

> Write these before the code. Run them and confirm they fail because the feature is missing.

- [ ] T007 [QA] [P] [US1] API acceptance tests of what a caller of [endpoint] gets, in apps/api/[test path]
- [ ] T008 [QA] [US1] Browser acceptance tests of the main path and main error of US1, using the names in the Penpot design, in tests/e2e/[name].spec.ts
- [ ] T009 [QA] [US1] One automatic accessibility check of [page] in tests/e2e/[name].spec.ts

### Build for User Story 1

- [ ] T010 [DEV] [US1] Implement [endpoint] with its FluentValidation rules in apps/api/[path], and unit tests only for what its API tests cannot reach or would be slow to cover
- [ ] T011 [DEV] [US1] Regenerate the API client in packages/api-client/
- [ ] T012 [DESIGN] [P] [US1] Build [component] in packages/ui/[path], with component tests only for what no browser or API test covers
- [ ] T013 [DEV] [US1] Load the data for [page] in apps/web/src/routes/[path]/+page.server.ts

### Check User Story 1

- [ ] T014 [QA] [US1] Run all tests except the slow `verify:tooling`, list requirements of spec.md that are not met, not tested or unclear, and check the story in the browser against the Penpot design; turn each bug into a failing test

**Checkpoint**: User Story 1 works and passes its acceptance tests on its own. With a person's agreement, open the draft pull request now (see CLAUDE.md), so that its checks run from here on.

---

## Phase 4: User Story 2 - [Title] (Priority: P2)

[Same four parts: Design, Acceptance tests (REQUIRED), Build, Check]

---

[Add more user story phases as needed, following the same pattern]

---

## Phase N: Polish & Cross-Cutting Concerns

**Purpose**: Improvements that affect several user stories

- [ ] TXXX [DEV] [P] Update the README and the commands table in CLAUDE.md
- [ ] TXXX [DEV] Check the performance limits from plan.md
- [ ] TXXX [QA] Full test run with `vp run verify`, and browser check of the whole feature

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: no dependencies
- **Foundational (Phase 2)**: depends on Setup and blocks all user stories
- **User Stories (Phase 3+)**: depend on Foundational, then run in priority order (P1 → P2 → P3)
- **Polish (Final Phase)**: depends on the user stories being complete

### Within Each User Story

- Design → acceptance tests → build → check
- API acceptance tests may run alongside the design
- Acceptance tests MUST exist and fail before any build task of that story starts
- Inside each build task, a failing test comes first, at the level "Tests" above asks for
- Models before services, services before endpoints, endpoints before the pages that use them

### Parallel Opportunities

- `[P]` tasks run in parallel, each agent in its own worktree (see CLAUDE.md)
- Penpot design tasks never run in parallel with each other

---

## Implementation Strategy

1. Complete Setup and Foundational
2. Complete User Story 1, then stop and check it on its own (MVP)
3. Add each next story the same way; each story adds value without breaking earlier ones

---

## Notes

- Every task has an owner, and every story has acceptance tests
- The agent that finds a problem reports it; the owner fixes it as a new task
- Commit after each task or logical group
- Avoid vague tasks, two tasks changing the same file in parallel, and dependencies between stories that break their independence
