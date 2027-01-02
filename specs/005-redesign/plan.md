# Implementation Plan: Redesign

**Branch**: `005-redesign` | **Date**: 2027-01-02 | **Spec**: [spec.md](spec.md)

## Summary

Give every page the racing look by changing the shared design values, fonts and components first, then the pages (stories 1 and 2). Then let the header show "Account" or "Log in", after a check that reads the session without keeping it alive (story 3). Decisions and sources are in [research.md](research.md).

## Technical Context

- **Language**: TypeScript (SvelteKit 3.7.0, Svelte, Tailwind 4.3.5), C# on .NET 10
- **New dependencies**: `@fontsource/roboto-condensed` 6.0.1 and `@fontsource/inter` 6.0.2 (the fonts the human chose, OFL-1.1, served by our own app)
- **Removed dependencies**: `@fontsource-variable/exo-2`, `@fontsource-variable/sofia-sans`
- **Storage**: PostgreSQL. No change and no migration ([data-model.md](data-model.md))
- **Testing**: xUnit v3, Vitest, Playwright with axe
- **Performance**: 150 KB of scripts and 500 KB in total for each page. Today the largest page has 96 KB and 182 KB. The four font faces are about 189 KB as the size script counts them. With them, the largest page has 291 KB, measured on 2027-01-02
- **Constraints**: dark only, WCAG 2.2 AA, no change of behaviour except the header link
- **Scale**: 16 pages and the error page, one new API action, one new web address

## Constitution Check

| Principle | Result |
|---|---|
| I. Spec first | Pass |
| II. Small, tested slices | Pass: tests first for each story |
| III. Clean boundaries | Pass: `packages/ui` gets the state of the header through props and makes no calls |
| V. Performance | Pass: same limits, four font faces |
| VI. Server protects shared data | Pass: the header link is a help only. The account pages keep their checks |
| VII. Language and accessibility | Pass: the one new line is in the translation files, capitals come from CSS |
| VIII. Own identity | Pass: original shapes, free fonts, licences recorded |
| Added dependency has a reason | Pass: see above |

No exception. Checked again after design: the same.

## Design

**Design values.** `tokens.json` has one set of colours instead of `light` and `dark`, and new names for what the boards need. `build.ts` writes `color-scheme: dark` and no media query. Fonts and shapes are in [contracts/look.md](contracts/look.md).

**Components** (`packages/ui`). The existing ones get the new look and keep their props. New: the start lights (replaces `mark.svelte`), the two-part layout and the header's link area.

**Two-part pages.** The root layout chooses by route identifier, not by route groups, which would change the identifiers in the logs. An error page always has the normal layout.

**Header on two-part pages.** The 1280 boards show no header bar there, but FR-011 and FR-012 need the link on every page. The spec wins, as the human confirmed on 2027-01-02: on wide screens the header is transparent over the top of the page, and shows only the link, at the top right of the form part. The product name stays in it for screen readers and the keyboard, and becomes visible while it has the focus, as the skip link does (FR-015).

**Login check.** Rules in [contracts/session-check.md](contracts/session-check.md):

```mermaid
sequenceDiagram
  participant B as Browser (layout)
  participant W as Web server
  participant A as API
  B->>W: GET /session, after each page
  W->>A: GET /api/v1/sessions/current, only with a session cookie
  A-->>W: loggedIn, without writing activity
  W-->>B: loggedIn, never stored
```

After logging in, logging out and deleting the account, the form itself sets the new state before the next page appears.

**Dark only elsewhere.** `app.html` gets `<meta name="color-scheme" content="dark">`. A new `error.html` replaces SvelteKit's own plain error page, which is white on a device in light mode ([research.md](research.md), section 2). It has the same fixed text as today. `.claude/agents/designer.md`, `.specify/templates/overrides/tasks-template.md`, `docs/licences.md` and comments that name light mode are updated. The browser checks stop running everything in both modes: one test shows that a device in light mode gets the dark look. ADR 0004 gets a line about the read without activity.

## Project Structure

```text
specs/005-redesign/          plan.md, research.md, data-model.md, quickstart.md,
                             contracts/look.md, contracts/session-check.md
packages/tokens/             one dark set of values
packages/ui/src/             components, styles.css; numbers.css removed
apps/web/src/routes/         page markup; new session/+server.ts
apps/web/src/lib/            new session-link.svelte.ts
apps/web/src/                app.html; new error.html
apps/web/static/             favicon.svg, licences/
apps/api/src/LightsOut.Api/Features/Sessions/   one more action
tests/e2e/browser/           tests of the look and the header
```

## Order of work

1. **Story 1**: tokens, fonts, shared components, header and footer, two-part layout, the sign-up, log-in and password pages.
2. **Story 2**: home, account, legal, status and error pages, the plain `error.html`, the favicon.
3. **Story 3**: API action, generated client, web address, header state.

Between stories 1 and 2, the other pages have the new colours and parts but not yet their own layout.

## Risks

- **Tests that look for "Log in"**: the helper `link` already searches inside `main`, so a second link in the header does not break it. Only the base page test expects the header links.
- **Tests that count requests**: `us6-base-page.spec.ts` holds back and counts the page's requests for data, and the header now sends `GET /session` too. QA leaves that address out there in story 3, without changing what the test proves.
- **Penpot**: board export works only for the page that is open, and Penpot is slow.
