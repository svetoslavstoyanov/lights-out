# Implementation Plan: Project Setup

**Branch**: `001-project-setup` | **Date**: 2026-12-24 | **Spec**: [spec.md](./spec.md)

## Summary

Create the monorepo that every later feature builds on: a SvelteKit web app, a .NET API, PostgreSQL, a test mail server, a generated API client, shared design values, all kinds of tests and the checks on pull requests. A status page proves the whole chain by carrying one small report from the database to the browser.

PostgreSQL and the mail server run in Docker Compose. During development, the web app and API run on the host so that changes reload quickly. In production everything will run in Docker, and those images come with the first deployment after 002. The API build writes an OpenAPI file, and the web app's types, Zod rules and functions are generated from it. Each checkout gets its own ports and names, so several can run at once. The reasons and sources are in [research.md](./research.md).

## Technical Context

**Language/Version**: TypeScript 6.0.3 on Node 26 LTS (26.15.1); C# on .NET 10 (LTS)

**Primary Dependencies**: Vite+ 1.11, SvelteKit 3.7, Svelte 5, Tailwind 4, shadcn-svelte, Paraglide 3, Hey API 0.99, Zod 4; ASP.NET Core 10 and EF Core 10 with Npgsql. Reasons are under [Dependencies](#dependencies).

**Storage**: PostgreSQL 18. This feature creates no product tables, only an empty first migration.

**Testing**: Vitest (unit), xUnit v3 with Testcontainers (API with a real database), Playwright with axe (browser and accessibility)

**Target Platform**: Development on Windows, macOS and Linux; current desktop browsers

**Project Type**: Web application in a monorepo

**Performance Goals**: Start in under 60 seconds after installation; all pull request checks in under 10 minutes; the limits under [Performance limits](#performance-limits)

**Constraints**: Settings come from the environment; no fixed ports or database names; no text for players in code or API answers; WCAG 2.2 AA

**Scale/Scope**: One page, one endpoint, two apps, three packages

No open `NEEDS CLARIFICATION` items remain.

## Constitution Check

Checked before research and again after the design. No violations.

| Principle | Result | How the plan meets it |
|---|---|---|
| I. Spec First | Pass | The spec is approved. No product code is written before `tasks.md`. |
| II. Small, Tested Slices | Pass | The status page is the first full slice. QA writes acceptance tests before the code. Each test kind has a real example. |
| III. Clean Boundaries | Pass | `packages/sim` and `packages/engine` are not created. Packages import only public exports, checked by lint. |
| IV. A Simulation We Can Verify | Not applicable | No simulation yet. |
| V. Performance Is a Feature | Pass | The reference laptop and limits are recorded below. CI checks page download size from now on. |
| VI. The Server Protects Shared Data | Pass | No protected data yet. Gitleaks checks for secrets. Request rules will be defined on server models only. |
| VII. Ready for Every Language and Player | Pass | Paraglide from the first text, a hidden test language, and API errors with codes only. |
| VIII. Our Own Identity | Pass | Product name, domain and support address are one setting each. |
| Technology and Structure | Pass | TanStack, SignalR, Rapier and Three.js wait for the first feature that needs them. |

## Performance limits

The reference laptop is a **Lenovo ThinkPad T490s**: Intel Core i7-8665U, Intel UHD Graphics 620, 32 GB memory, 1920x1080, current stable Chrome, plugged in.

Approved on 2026-12-24. They move to `docs/performance.md` when the feature is built.

| Limit | Value | Checked from |
|---|---|---|
| Frame time while driving, 95th percentile | 16.7 ms | 006, on the reference laptop |
| JavaScript for a menu or data page, compressed | 150 KB | 001, in CI |
| Everything downloaded by a menu or data page, compressed | 500 KB | 001, in CI |
| First download before driving, compressed | 40 MB | 006, in CI |
| Browser memory on a menu or data page | 100 MB | 001, by QA on the reference laptop |
| Browser memory while driving | 1 GB | 006, on the reference laptop |

Shared CI machines have no comparable graphics card, so frame time is measured on the reference laptop.

## Project Structure

### Documentation (this feature)

```text
specs/001-project-setup/
├── spec.md
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/
│   ├── openapi.yaml       # status endpoint and error format
│   ├── errors.md          # error codes and rules
│   ├── configuration.md   # settings and per-checkout values
│   └── commands.md        # the documented commands
└── tasks.md               # written by /speckit-tasks
```

### Source Code (repository root)

```text
.
├── package.json, pnpm-workspace.yaml, pnpm-lock.yaml, .node-version
├── vite.config.ts               # format and lint rules for the workspace
├── eslint.config.js             # Svelte files only
├── compose.yaml                 # PostgreSQL and Mailpit
├── .env.example                 # every setting, no real secrets
├── .github/workflows/checks.yml
├── scripts/                     # Node scripts written in TypeScript
│   ├── setup.ts                 # installs everything
│   ├── start.ts                 # starts everything
│   ├── instance.ts              # ports and names for this checkout
│   ├── settings.ts              # reads and checks settings
│   ├── tools.ts                 # checks the installed tools
│   ├── programs.ts              # runs and stops other programs
│   ├── services.ts              # Docker Compose
│   ├── database.ts              # add, apply and reset database changes
│   ├── test-e2e.ts              # browser tests with their own app
│   ├── generate.ts              # OpenAPI file, client, tokens, test language
│   ├── test-language.ts         # makes en-XA from English
│   ├── verify.ts                # all checks, or one group
│   ├── page-size.ts             # download limits
│   └── release-source.ts        # only develop may go into main
├── apps/
│   ├── api/
│   │   ├── LightsOut.slnx, global.json
│   │   ├── Directory.Build.props, Directory.Packages.props
│   │   ├── openapi/v1.json      # written by the build, committed
│   │   ├── src/LightsOut.Api/
│   │   │   ├── Program.cs
│   │   │   ├── Status/          # endpoint, model, database check
│   │   │   ├── Errors/          # shared error format and codes
│   │   │   ├── Settings/        # settings checked at startup
│   │   │   ├── Logging/         # JSON logs with trace IDs
│   │   │   └── Data/            # DbContext and Migrations/
│   │   └── tests/
│   │       ├── LightsOut.Api.Tests/            # developer
│   │       └── LightsOut.Api.AcceptanceTests/  # QA
│   └── web/
│       ├── project.inlang/, messages/en.json, messages/en-XA.json
│       └── src/
│           ├── env.ts           # declared and validated settings
│           ├── hooks.server.ts  # language, request ID, logs
│           ├── lib/             # API access, error texts, languages
│           └── routes/          # base layout and status page
├── packages/
│   ├── api-client/              # src/generated/ plus a small fetch setup
│   ├── tokens/                  # tokens.json and the CSS made from it
│   └── ui/                      # shadcn-svelte components
├── tests/e2e/                   # Playwright: tooling/, browser/, outage/
└── docs/
    ├── performance.md
    └── decisions/               # 0001 per-checkout settings, 0002 TypeScript 6, 0003 merge rules
```

**Structure Decision**: This is the constitution's structure without `packages/sim` and `packages/engine`, which feature 006 adds (FR-002). API code is grouped by feature in one project. More .NET projects would add layers with nothing to separate yet.

## Design

### One request through every layer

```mermaid
sequenceDiagram
  participant B as Browser
  participant W as Web server
  participant A as API
  participant D as PostgreSQL
  B->>W: GET /status
  W->>W: Create trace ID and API client for this request
  W->>A: GET /api/v1/status (traceparent)
  A->>D: SELECT 1, limit 2 s
  D-->>A: Result or failure
  A-->>W: 200 status report
  W-->>B: Page with translated text
  Note over W,A: No answer in 3 s: the page still loads and says the service is unavailable
```

- The status page loads its data in `+page.server.ts`. The API's address is a private setting.
- In development, Vite forwards the browser's `/api` requests to the API, so the browser sees one origin.
- The web server starts a new W3C trace ID for each request, sends it to the API and writes it in its own log lines. An API error returns the same ID.
- Logs are JSON lines with method, route, status, duration and trace ID. Headers, bodies and query strings are never logged.

### Separate copies

`setup.ts` writes `.instance.env` once for each checkout. It is ignored by git and does not match `.worktreeinclude`, so a new worktree never copies another checkout's ports. The rules are in [contracts/configuration.md](./contracts/configuration.md).

### Tests

| Kind | Where | Owner | How it stays separate |
|---|---|---|---|
| Web unit | Next to the code | the code's owner | No network |
| API unit and integration | `LightsOut.Api.Tests` | developer | Testcontainers picks a free port |
| API acceptance | `LightsOut.Api.AcceptanceTests` | QA | Testcontainers picks a free port |
| Browser and accessibility | `tests/e2e` | QA | Own Compose project and test ports for each checkout |

- Browser tests run against their own copy of the stack, so stopping its database never touches the developer's. Tests that stop a service run alone, after the others.
- The stopped-API test uses a second web server whose API address has nothing listening. The test language is off there, which also proves that it can be refused.
- Error tests need endpoints that fail on purpose. They exist only inside the test host, never in the product.

### Checks on pull requests

This feature writes the GitHub Actions workflow `.github/workflows/checks.yml`. Its jobs run at the same time. Each job calls the documented local command.

| Job | Catches |
|---|---|
| `web` | Format, lint, types, unit tests, build and page size |
| `api` | Format, analyzer warnings, build, tests with a real database |
| `browser` | Browser and accessibility tests |
| `generated` | Outdated API client, tokens or test language, and database model changes without a migration |
| `secrets` | Secrets, using Gitleaks |
| `platforms` | Setup, unit tests and builds on Windows and macOS |
| `release-source` | A pull request into `main` from any branch except `develop` |

After every job has passed once, they become required checks in the existing GitHub ruleset for `develop` and `main`, and branches must be up to date before merging. That last rule is what exposes two conflicting database changes. You already agreed to this change to the ruleset.

### Claude Code

Agents, skills and tools already exist: Chrome DevTools and Penpot in `.mcp.json`, and GitHub through the `gh` command with each person's own login. This feature adds what depends on the commands:

- the filled command table in `CLAUDE.md`
- a hook that formats each edited file, and a `Stop` hook that runs the fast checks
- a deny rule for edits in `packages/api-client/src/generated/`

## Dependencies

Exact versions are locked in `pnpm-lock.yaml`, `Directory.Packages.props` and NuGet lock files. All are free to use; their licences are checked when they are added.

| Dependency | Why it is needed |
|---|---|
| `vite-plus` 1.11.1 | The constitution's frontend toolchain: Vite, Vitest, Oxlint, Oxfmt and tasks |
| `svelte`, `@sveltejs/kit` 3.7.0, `@sveltejs/adapter-node` 6.0.8 | Web app |
| `@sveltejs/vite-plugin-svelte` 7.4.0, `@types/node` 26.6.12 | Required by SvelteKit, and Node types for the scripts; both come with the SvelteKit template |
| `typescript` 6.0.3, `svelte-check` 4.8.2 | Type checks, including `.svelte` files |
| `eslint` 10, `eslint-plugin-svelte`, `typescript-eslint` | Svelte rules that Oxlint does not have |
| `tailwindcss` and `@tailwindcss/vite` 4.3.5, `shadcn-svelte` 1.8.2 | Component base from the constitution; the Vite plugin turns the classes into CSS during the build |
| `tailwind-variants`, `clsx`, `tailwind-merge` | Variants and class names in shadcn-svelte components; added with the first component that uses them |
| `@fontsource-variable/exo-2`, `@fontsource-variable/sofia-sans` 5.3.1 | Free fonts from Google Fonts, served by our own app. Their licence (OFL 1.1) is recorded in `docs/licences.md` before use. |
| `@inlang/paraglide-js` 3.5.1, `@inlang/plugin-message-format` 4.6.4 | Translations. The plugin reads the message files; without it, Paraglide downloads the same plugin from a CDN during each build. |
| `@hey-api/openapi-ts` 0.99.0, `zod` 4 | Generated client and validation rules |
| `@playwright/test`, `@axe-core/playwright` | Browser and accessibility tests |
| `Microsoft.AspNetCore.OpenApi`, `Microsoft.Extensions.ApiDescription.Server` | OpenAPI file written by the build |
| `Npgsql.EntityFrameworkCore.PostgreSQL` 10.0.4, `dotnet-ef` and `Microsoft.EntityFrameworkCore.Design` 10.0.16 | Database access and migrations. The tool needs the Design package, which is used only during development and is not part of the published API. `Microsoft.EntityFrameworkCore.Relational` is pinned to the same version, because Npgsql asks for an older one. |
| `xunit.v3`, `Testcontainers.PostgreSql`, `Microsoft.AspNetCore.Mvc.Testing` | API tests with a real database |
| PostgreSQL 18.7, Mailpit 1.35.1, Gitleaks 8.30.1 (containers) | Database, local mail, secret check |

Not added yet: TanStack (002, with the first form), an email library (002, with the first email), OpenTelemetry (trace IDs already work without it).

## Risks

| Risk | Answer |
|---|---|
| The Vite+ check guide does not mention `.svelte` files | The first task tries `vp check` on one badly formatted and one faulty component. If formatting is missing, Prettier with its Svelte plugin formats only those files. |
| Hey API is below 1.0 and may change between minor versions | The exact version is locked and its output is committed, so an update shows as a diff. |
| Building the OpenAPI file runs the API's startup code | Checks of required settings are skipped in that mode. The build must work without a database. |
| The browser tests' database keeps its data between runs | Harmless now, because nothing writes data. The plan of 002 must decide how each run starts clean. |
| Hosted Windows and macOS runners cannot run this Linux container stack | CI proves setup, unit tests and builds there. Someone must run the quickstart once on each system before SC-007 is fully proven. |

## Complexity Tracking

No constitution violations to justify.
