---

description: "Tasks for the redesign"
---

# Tasks: Redesign

**Input**: Design documents from `/specs/005-redesign/`

**Prerequisites**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md), [data-model.md](data-model.md), [contracts/look.md](contracts/look.md), [contracts/session-check.md](contracts/session-check.md), [quickstart.md](quickstart.md)

**Tests**: REQUIRED (constitution, principle II). QA writes acceptance tests before the code they test. Each rule is tested once. Tests next to the code belong to the task that changes that code, and a failing one comes first.

**Design**: the boards in the Penpot file `lights-out` are approved (spec.md, "Design"), so no story has a Penpot design task. Where a board and the spec disagree, the spec wins. A state without its own board follows the page "Redesign - components". Two things the boards do not show are settled in spec.md, "Assumptions": the "Log in" link looks like the "Account" link, and the wide header's tagline looks like the small one.

**Setup and Foundational**: none. The shared look is the start of User Story 1, and there is no migration.

## Format: `[ID] [Owner] [P?] [Story] Description`

- **[Owner]**: `[QA]`, `[DESIGN]` or `[DEV]`, the agent that does the task.
- **[P]**: can run in parallel with the other `[P]` tasks next to it.
- **[Story]**: US1, US2 or US3.

---

## Phase 1: User Story 1 - A racing look from the first visit (Priority: P1) 🎯 MVP

**Goal**: the shared look (colours, fonts, header, footer, fields, buttons, messages) and the sign-up, log-in and password pages follow their boards, dark only.

**Independent Test**: sign up, confirm the email address, log in and reset a password at 1280 and 390 px, with the system in light mode, and compare each page with its board.

### Acceptance tests for User Story 1 (REQUIRED)

> Write these before the code. Run them and confirm they fail because the feature is missing.

- [X] T001 [QA] [US1] Browser acceptance tests in tests/e2e/browser/look.spec.ts: US1-AS1 a device in light mode gets the dark look, also for filled-in fields and scroll bars (`color-scheme`); AS2 two parts from 1024 px on log in, sign up, sign-up sent, confirm email, new link, forgot and reset password, one column below (research.md, sections 5 and 7); AS3 lights, product name and tagline once on every width, and on wide two-part pages beside the form, with the product name in the header visible while it has the focus; AS4 error icon, bold and underlined text, and a link inside an error with the normal text colour; FR-004 decoration hidden from screen readers and not animated. US1-AS5 is covered by the existing behaviour tests
- [X] T002 [QA] [US1] Make the existing browser checks dark only, without changing what they prove (SC-003): one mode in `expectAccessible` in tests/e2e/support/checks.ts, the comments about two colour modes in tests/e2e/support/checks.ts and tests/e2e/browser/pages.spec.ts, one set of colours (`color.primary`) in tests/e2e/browser/us6-colour.spec.ts, and the Tab order of wide two-part pages in `checkPage`

### Build for User Story 1

- [X] T003 [DESIGN] [US1] One dark set of values in packages/tokens/tokens.json with the names of contracts/look.md "Colours", each confirmed in Penpot; packages/tokens/build.ts writes `color-scheme: dark` and no media query; remake tokens.css; update build.test.ts and contrast.test.ts (every pair in use); add `<meta name="color-scheme" content="dark">` to apps/web/src/app.html
- [X] T004 [DESIGN] [US1] Fonts (research.md, sections 1 and 2): in packages/ui/package.json add `@fontsource/barlow` and `@fontsource/barlow-condensed` 6.0.3 and remove Exo 2 and Sofia Sans; in packages/ui/src/styles.css import the four faces only (latin and latin-ext), set the theme variables for the new colour names and the `:autofill` colours, and make `font-number` the heading font with `tabular-nums`; delete packages/ui/src/numbers.css and update styles.test.ts; replace the font licence texts in apps/web/static/licences/, the font rows and paragraph in docs/licences.md, and run `vp run generate`
- [X] T005 [DESIGN] [P] [US1] Start lights as packages/ui/src/start-lights.svelte, which replaces mark.svelte and mark.test.ts: `aria-hidden`, no animation, a border for forced colours; update the export in packages/ui/package.json and its use in apps/web/src/routes/+layout.svelte (contracts/look.md "Shared parts", research.md section 3)
- [X] T006 [DESIGN] [P] [US1] New look of the controls, with their props unchanged: packages/ui/src/button.svelte (slant drawn by a pseudo-element, focus ring a rectangle, busy and disabled), field.svelte, text-field.svelte, password-field.svelte, show-password.svelte, checkbox.svelte, link.svelte and looks.ts (research.md, sections 3 and 4)
- [X] T007 [DESIGN] [P] [US1] Errors and messages in packages/ui/src/field-error.svelte, message.svelte, hint-list.svelte and icons.ts: FR-003, own icon for each kind, centred, bar and own surface; a link inside an error has the normal text colour
- [X] T008 [DESIGN] [P] [US1] Titles and cards in packages/ui/src/page-title.svelte and card.svelte: stripe behind the title, capitals from CSS only (FR-005), long titles wrap without overlap
- [X] T033 [QA] [US1] Found in T006: tests/e2e/browser/us2-log-in.spec.ts compares `innerText`, which returns the capitals of the CSS (FR-005); compare without relying on the display case, also for the labels that T015 may draw in capitals
- [X] T009 [DESIGN] [US1] Header, footer and two-part layout: new packages/ui/src/header-link.svelte (prop `loggedIn: boolean | null`, as wide and high as the longer link even when empty, contracts/session-check.md "Header"; the app passes `true` until US3) and packages/ui/src/two-part.svelte, both exported in packages/ui/package.json; in apps/web/src/routes/+layout.svelte the new header and footer, the two parts chosen by route identifier and never for an error page, and the transparent header on wide two-part pages (plan.md, "Design"); add `layout_tagline` to apps/web/messages/en.json and run `vp run generate`; update apps/web/src/routes/base-page.test.ts where needed
- [X] T010 [DESIGN] [P] [US1] Lay out apps/web/src/routes/log-in/+page.svelte, sign-up/+page.svelte and sign-up/sent/+page.svelte as on their boards, including waiting and error states; texts and form wiring unchanged
- [X] T011 [DESIGN] [P] [US1] Lay out apps/web/src/routes/confirm-email/+page.svelte, confirm-email/new/+page.svelte, forgot-password/+page.svelte and reset-password/+page.svelte as on their boards, including waiting, success and error states; texts and form wiring unchanged

### Check User Story 1

- [X] T034 [DESIGN] [US1] The human chose other fonts after story 1: replace Barlow Condensed with Roboto Condensed (600 and 800 italic) and Barlow with Inter (400 and 700), as T004 did for Barlow, and update research.md section 1, contracts/look.md "Text" and plan.md
- [X] T035 [DESIGN] [US1] Agreed after T012: the stripe of a wrapped title sits under its last word, as on the boards; less padding in error banners on very narrow screens, so that words do not break (long titles may); in forced colours the title stripe does not look like stray brackets and the message icons can be seen
- [X] T036 [DESIGN] [US1] The human asked for it on 2027-01-02, after T034 and T035: update the boards of the redesign in Penpot to match the app (Roboto Condensed and Inter, bold standalone links, the 420 px column of the log-in page, the "Account" link on wide two-part pages, the tagline in the wide header, and what else was agreed); leave the old boards
- [X] T012 [QA] [US1] Run all tests except the slow `verify:tooling`, list requirements of spec.md that are not met, not tested or unclear, and check the story in the browser against the Penpot boards at 1280 and 390 px; turn each bug into a failing test

**Checkpoint**: User Story 1 works on its own. The other pages have the new colours and parts, but not yet their own layout. Ask the human once for permission to push and open the draft pull request (CLAUDE.md).

---

## Phase 2: User Story 2 - The same look on every other page (Priority: P2)

**Goal**: home, account, legal, status and error pages follow their boards, also the plain error page and the tab icon.

**Independent Test**: open these pages at 1280 and 390 px and compare each with its board.

### Acceptance tests for User Story 2 (REQUIRED)

- [X] T013 [QA] [US2] First, as the human agreed on 2027-01-02 if it stays small and fast: also run axe inside `expectFitsSmallScreen` (320 px, 100% and 200% text), time the browser tests before and after, and report the difference (SC-002). Then: Browser acceptance tests in tests/e2e/browser/look.spec.ts: US2-AS3 the status page tells "database or service does not answer" with an icon and words; AS4 unknown address, unexpected error and no connection show the error layout with a reference that can be selected and copied; SC-002 `expectAccessible` and `expectFitsSmallScreen` (320 px, 200% text) on the unexpected error, no connection and plain error.html (the unknown address is in pages.spec.ts); FR-006 the tab icon is the mark with four lights in the new orange. AS1 and AS2 are covered by the existing behaviour tests and tests/e2e/browser/pages.spec.ts

### Build for User Story 2

- [X] T014 [DESIGN] [P] [US2] Home and "account deleted": apps/web/src/routes/+page.svelte and account-deleted/+page.svelte
- [X] T015 [DESIGN] [P] [US2] Account pages, with texts and form wiring unchanged: apps/web/src/routes/account/+page.svelte, account/display-name/+page.svelte, account/password/+page.svelte and account/delete/+page.svelte; long names and email addresses wrap
- [X] T016 [DESIGN] [P] [US2] Legal pages, all sections kept: packages/ui/src/legal-page.svelte, apps/web/src/routes/terms/+page.svelte and privacy/+page.svelte
- [X] T017 [DESIGN] [P] [US2] Status page: packages/ui/src/status/state-indicator.svelte, status-details.svelte, status-parts.svelte and apps/web/src/routes/status/+page.svelte, each state with an icon and words
- [X] T018 [DESIGN] [P] [US2] Error pages: apps/web/src/routes/+error.svelte in the normal layout, and new apps/web/src/error.html with today's fixed text, our dark colours in its style element, a font of the device and nothing to load (research.md, section 2), with a unit test in apps/web/src/error-page.test.ts
- [X] T019 [DESIGN] [P] [US2] Tab icon apps/web/static/favicon.svg: the mark with four lights, one out, in the `primary` colour, the shape of today's packages/ui/src/mark.svelte (not the start lights of the boards)

### Check User Story 2

- [X] T020 [QA] [US2] Run all tests except the slow `verify:tooling`, list requirements of spec.md that are not met, not tested or unclear, and check the story in the browser against the Penpot boards at 1280 and 390 px; turn each bug into a failing test

**Checkpoint**: every page has the new look. Push and fix failed checks.

### Added after the check of User Story 2 (agreed on 2027-01-02)

- [X] T039 [QA] [US2] A failing browser test: the unknown address, the unexpected error and no connection each show an icon, hidden from screen readers, with their words (FR-003)
- [X] T040 [DESIGN] [US2] Add those icons (not the "!" of form errors) to the app and their boards; in Penpot also: large buttons 260 px on the account boards, the flag instead of "!" on the warning of the delete boards, and no last-checked time on the "service unavailable" board

---

## Phase 3: User Story 3 - The header knows who is logged in (Priority: P3)

**Goal**: the header shows "Account" or "Log in", after a check that does not keep the session alive.

**Independent Test**: open the same public page logged out, logged in and after the session has ended.

### Acceptance tests for User Story 3 (REQUIRED)

- [X] T021 [QA] [P] [US3] API acceptance tests of `getSession` in apps/api/tests/LightsOut.Api.AcceptanceTests/SessionCheckTests.cs, from contracts/session-check.md "API": true and false for each kind of session, no write of the session (SC-005, with the test clock near both time limits), no cookie, no limit counted, no security record, `no-store`; add the operation to the public list in PrivateEndpointTests.cs
- [X] T022 [QA] [P] [US3] Browser acceptance tests in tests/e2e/browser/header-link.spec.ts: US3-AS1 to AS4 (AS3 for log-in, log-out and deletion; AS4 for a slow and a failed check, where the page does not move, also at 320 px with 200% text), the back button after a log-out shows no private data, and `GET /session` answers `no-store` and `false` without a cookie. AS5 is tested in T021
- [X] T023 [QA] [US3] Update the existing tests of the header links, without changing what they prove: the link expected in the Tab order in `checkPage` (tests/e2e/support/checks.ts) and its callers, and in tests/e2e/browser/us6-base-page.spec.ts the header links, leaving `/session` out of the counted requests (plan.md, "Risks"); in tests/e2e/browser/us3-reset.spec.ts, replace the click on "Account" after the reset: the header shows "Log in" and no "Account", and opening `/account` leads to the log-in page without showing the email address

### Build for User Story 3

- [X] T037 [QA] [US3] Found in T015, a fault from before this feature: the account pages set `data-sveltekit-preload-data="off"`, which SvelteKit does not accept, so hovering may load a private page and keep the session alive. Checked in T037: it does not preload today, so the fault is only the invalid value. A failing test that shows it (apps/web/src/routes/account/page.test.ts expects "off" today)
- [X] T038 [DEV] [US3] Fix T037: `"false"` on the four account pages
- [X] T024 [DEV] [US3] `GET /api/v1/sessions/current` (`getSession`) in apps/api/src/LightsOut.Api/Features/Sessions/ (SessionsController.cs, Services/SessionService.cs, Repositories/SessionRepository.cs), reading `Session.LastActivityAt` as in data-model.md "Session (read only)" and never writing it; unit tests only for what T021 cannot reach (security: start with `model: opus`)
- [X] T025 [DEV] [US3] Run `vp run generate` to remake apps/api/openapi/v1.json and the client in packages/api-client/
- [X] T041 [QA] [US3] Found in T024: in apps/api/tests/LightsOut.Api.AcceptanceTests/EndpointTests.cs, add `getSession` to the list of all endpoints, and compare the methods in `Allow` without their order, which has no meaning in HTTP
- [X] T026 [DEV] [US3] New apps/web/src/routes/session/+server.ts as in contracts/session-check.md "Web", with unit tests in apps/web/src/routes/session/server.test.ts
- [X] T027 [DEV] [US3] New apps/web/src/lib/session-link.svelte.ts with unit tests in session-link.test.ts (also FR-014: the old state stays until the new answer arrives), and the option of `createActionForm` in apps/web/src/lib/action-form.svelte.ts that sets the state before the next page (contracts/session-check.md "Browser")
- [X] T028 [DEV] [US3] Wire the state: in apps/web/src/routes/+layout.svelte call `check()` from `afterNavigate` and on `pageshow`, and pass the state to `header-link`; use the new option in apps/web/src/routes/log-in/+page.svelte, account/+page.svelte (logout) and account/delete/+page.svelte; add the read without activity to docs/decisions/0004-sessions.md; update apps/web/src/routes/base-page.test.ts

### Check User Story 3

- [X] T029 [QA] [US3] Run all tests except the slow `verify:tooling`, list requirements of spec.md that are not met, not tested or unclear, and check the story in the browser; turn each bug into a failing test

**Checkpoint**: all three stories work. Push and fix failed checks.

---

### Added after the check of User Story 3 (agreed on 2027-01-02)

- [ ] T042 [QA] [US3] A failing test: after "Try again" on the no-connection page leads to the wanted page, the header has its link without another navigation (FR-011)
- [ ] T043 [DEV] [US3] Fix T042
- [ ] T044 [DESIGN] [US3] In Penpot, the boards of logged-out pages show "Log in" where they show "Account"

## Phase 4: Polish & Cross-Cutting Concerns

- [X] T030 [DEV] Remove light mode from the instructions and comments (FR-002): .claude/agents/designer.md, .specify/templates/overrides/tasks-template.md, scripts/colours.ts, and any other place that `git grep -niE "light mode|light and dark|prefers-color"` finds outside specs/ and .claude/addy/; the constitution is not changed
- [X] T031 [DEV] Check the download limits of every page (SC-004: 150 KB of scripts, 500 KB in total) with scripts/page-size.ts, and update docs/performance.md if it states measured sizes
- [ ] T032 [QA] Full test run with `vp run verify`, and the whole feature in the browser: every page and state with a board at 1280 and 390 px, with each remaining difference listed for the human (SC-001); by hand the keyboard only, 320 px, 200% text, fonts blocked, forced colours and a print preview of the terms (SC-002, quickstart.md); no old colour, font or light mode anywhere (SC-006)

---

## Dependencies & Execution Order

### Phases

- US1 → US2 → US3 → Polish. US2 needs the shared parts of US1. US3 needs the `header-link` component of T009.

### Within each story

- US1: T001 → T002 → T003 → T004 → T005 to T008 → T009 → T010 and T011 → T012
- US2: T013 → T014 to T019 → T020
- US3: T021 and T022 → T023 → T024 → T025 → T026 → T027 → T028 → T029
- Polish: T030 → T031 → T032

### Parallel opportunities

Each `[P]` task runs in its own worktree (CLAUDE.md).

| Story | Run together | Note |
|---|---|---|
| US1 | T005, T006, T007, T008 | Each keeps its styles in its own components, not in styles.css |
| US1 | T010, T011 | Different pages |
| US2 | T014 to T019 | Different files |
| US3 | T021 alongside T022 | Different test projects; T022 may follow in the main checkout |

---

## Implementation Strategy

1. **MVP**: User Story 1. Stop and check it on its own.
2. Add User Story 2, so that no page looks old.
3. Add User Story 3, the only change of behaviour.
4. Polish, then the full QA run and the code review (CLAUDE.md, step 5).

One pull request, 32 tasks, within the limit of 40.

## Notes

- Redesigned pages keep their texts, names and roles, so that the behaviour tests keep passing (FR-010, SC-003). A failing behaviour test is a fault in the change, not in the test.
- Commit after each task. The agent that finds a problem reports it; the owner fixes it as a new task.
- The human decided on 2027-01-02 that in this feature only T024, the API task, starts `developer` with Opus. The other session tasks (T026 to T028) are frontend and keep the model of its own file.
