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

**Target Platform**: Development on Linux; current desktop browsers

**Project Type**: Web application in a monorepo

**Performance Goals**: Start in under 60 seconds after installation; all pull request checks in under 10 minutes; the limits under [Performance limits](#performance-limits)

**Constraints**: Settings come from the environment; no fixed ports or database names; no text for players in code or API answers; WCAG 2.2 AA

**Scale/Scope**: Two pages (start and status), one endpoint, two apps, three packages

No open `NEEDS CLARIFICATION` items remain.

## Constitution Check

Checked before research and again after the design. No violations.

| Principle | Result | How the plan meets it |
|---|---|---|
| I. Spec First | Pass | The spec is approved. No product code is written before `tasks.md`. |
| II. Small, Tested Slices | Pass | The status page is the first full slice. QA writes acceptance tests before the code. Each test kind has a real example. |
| III. Clean Boundaries | Pass | `packages/sim` and `packages/engine` are not created. Packages import only public exports, checked by lint. |
| IV. A Simulation We Can Verify | Not applicable | No simulation yet. |
| V. Performance Is a Feature | Pass | The reference laptop and limits are recorded in `docs/performance.md`. CI checks page download size from now on. |
| VI. The Server Protects Shared Data | Pass | No protected data yet. Gitleaks checks for secrets. Request rules will be defined on server models only. |
| VII. Ready for Every Language and Player | Pass, with one exception in [Complexity Tracking](#complexity-tracking) | Paraglide from the first text, a hidden test language, and API errors with codes only. |
| VIII. Our Own Identity | Pass | Product name, domain and support address are one setting each. |
| Technology and Structure | Pass | TanStack, SignalR, Rapier and Three.js wait for the first feature that needs them. |

## Performance limits

The limits, the reference laptop and how each limit is measured are in [docs/performance.md](../../docs/performance.md). They were approved on 2026-12-24.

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

The folders of the API are older than feature 004. Today's are in [0007](../../docs/decisions/0007-api-structure.md).

```text
.
├── package.json, pnpm-workspace.yaml, pnpm-lock.yaml, .node-version
├── vite.config.ts               # format, lint and unit test settings for the workspace
├── eslint.config.js             # Svelte files only
├── tsconfig.json                # types of scripts and browser tests
├── compose.yaml                 # PostgreSQL and Mailpit
├── .env.example                 # every setting, no real secrets
├── .worktreeinclude             # ignored files that a new worktree gets
├── .github/workflows/checks.yml
├── .mcp.json, .claude/          # tools, agents, skills and hooks of Claude Code
├── scripts/                     # Node scripts written in TypeScript, and two for Bash
│   ├── setup.ts                 # installs everything
│   ├── start.ts                 # starts everything
│   ├── instance.ts              # ports and names for this checkout
│   ├── settings.ts              # reads and checks settings
│   ├── tools.ts                 # checks the installed tools
│   ├── programs.ts              # runs and stops other programs
│   ├── services.ts              # Docker Compose
│   ├── database.ts              # add, apply and reset database changes
│   ├── clean.ts                 # empties .tmp/, the folder for temporary files
│   ├── test-api.ts              # API tests
│   ├── test-e2e.ts              # browser tests with their own app
│   ├── generate.ts              # OpenAPI file, client, tokens, test language, licence texts
│   ├── test-language.ts         # makes en-XA from English
│   ├── notices.ts, licences/    # licence texts of the code that players receive
│   ├── verify.ts                # all checks, or one group
│   ├── outdated.ts              # finds outdated generated files
│   ├── colours.ts               # finds colours written directly in components
│   ├── page-size.ts             # download limits
│   ├── release-source.ts        # only develop may go into main
│   ├── verify-setup.sh          # checks the tools and files that agents need
│   └── install-addy-skills.sh   # updates the copied skills
├── apps/
│   ├── api/
│   │   ├── LightsOut.slnx, global.json
│   │   ├── Directory.Build.props, Directory.Packages.props
│   │   ├── .config/dotnet-tools.json
│   │   ├── openapi/v1.json      # written by the build, committed
│   │   ├── src/LightsOut.Api/
│   │   │   ├── Program.cs
│   │   │   ├── Status/          # endpoint, model, database check
│   │   │   ├── Errors/          # shared error format and codes
│   │   │   ├── Settings/        # settings checked at startup
│   │   │   ├── Logging/         # JSON logs with trace IDs
│   │   │   ├── OpenApi/         # what the OpenAPI file says
│   │   │   └── Data/            # DbContext and Migrations/
│   │   └── tests/
│   │       ├── LightsOut.Api.Tests/            # developer
│   │       └── LightsOut.Api.AcceptanceTests/  # QA
│   └── web/
│       ├── project.inlang/, messages/en.json, messages/en-XA.json
│       ├── static/              # browser icon and licence texts
│       └── src/
│           ├── env.ts           # declared and validated settings
│           ├── hooks.server.ts  # language, request ID, logs
│           ├── hooks.client.ts  # recognises a lost connection
│           ├── lib/             # dates, error texts, languages, refreshing
│           │   └── server/      # trace IDs, errors for the log
│           └── routes/          # base layout, error page, start page and status page
├── packages/
│   ├── api-client/              # src/generated/ plus a small fetch setup
│   ├── tokens/                  # tokens.json, build.ts and the CSS it makes
│   └── ui/                      # components, on the base styles of shadcn-svelte
├── tests/e2e/                   # Playwright: tooling/, browser/, outage/
└── docs/
    ├── roadmap.md, performance.md, licences.md
    └── decisions/               # 0001 per-checkout settings, 0002 TypeScript 6; 0003 merge rules
```

**Structure Decision**: This is the constitution's structure without `packages/sim` and `packages/engine`, which feature 007 adds (FR-002). API code is grouped by feature in one project. More .NET projects would add layers with nothing to separate yet.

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
  Note over W,A: No usable answer in 3 s: the page still loads and says the service is unavailable
```

- The status page loads its data in `+page.server.ts`. The API's address is a private setting.
- In development, Vite forwards the browser's `/api` requests to the API, so the browser sees one origin.
- The web server starts a new W3C trace ID for each request, sends it to the API and writes it in its own log lines. An API error returns the same ID.
- Logs go to standard output as JSON, one line for each request, with the fields `method`, `route`, `status`, `durationMs` and `traceId`. The API keeps them inside the `State` object of .NET's own JSON format. The route is the pattern, such as `/status`, never the address with its values. Headers, bodies and query strings are never logged.
- An unexpected error in the web app adds one line with its trace ID, its name and the places in the code. Its message stays out, because it may repeat an address or a token. When the status page gets no usable report, the same kind of line gives the reason, with the API's status as `apiStatus` if it answered.
- An unexpected failure in the API adds one line with its trace ID, and the names and places in the code of the exception and its causes, never their messages, in every environment. An unavailable database is logged the same way, with PostgreSQL's error code if there is one. When a query fails, EF Core may add one line with the SQL, but without its values.
- During development, SvelteKit prints each address and the full error in the terminal as well. That helps debugging, stays on the developer's own computer, and never happens in a production build.
- A chosen language is kept in Paraglide's cookie `PARAGLIDE_LOCALE`. A language that is not allowed is ignored, and the server removes the cookie.

### Status page

The design is on the page **Status page** in the Penpot file `lights-out`. It shows every state at 1280 and 320 px in light and dark mode, and the refresh control. Three light samples have text that is at least 40% longer: database down at 1280 px, and service unavailable and refreshing at 320 px. Light boards use the design tokens. Dark boards hold a copy of the dark colours, because Penpot shows one theme at a time.

`{productName}` is the product name setting. The designs show it as "Lights Out". Example values are in *italics*.

| Message key | English text | Where |
|---|---|---|
| `status_page_title` | Status - {productName} | Browser title |
| `status_title` | {productName} status | `h1` |
| `status_intro` | {productName} uses an API to answer requests and a database to store data. This page shows whether both work. | Paragraph |
| `status_current_state` | Current state | `h2`, and the name of the region with the two parts |
| `status_api` | API | Part |
| `status_database` | Database | Part |
| `status_state_working` | Working | State of a part |
| `status_state_unavailable` | Unavailable | State of a part |
| `status_state_unknown` | Unknown | State of a part |
| `status_database_down_title` | The database cannot be reached | Message, database down |
| `status_database_down_text` | The API works, but the database does not answer. Try again in a moment. | Message, database down |
| `status_service_unavailable_title` | The service is unavailable | Message, service unavailable |
| `status_service_unavailable_text` | The API cannot be used right now, so the state of the database is unknown. Try again in a moment. | Message, service unavailable |
| `status_version` | Version | Label of *0.1.0* |
| `status_last_checked` | Last checked | Label of *Dec 24, 2026, 14:32:05 UTC* |
| `status_refresh` | Refresh status | Text and accessible name of the button |
| `status_refreshing` | Checking… | Text and accessible name of the busy button, and announced |
| `status_announce_working` | Everything is working | Announced only, not visible |

**Content**

- Working shows no message. The other two states show theirs between the introduction and "Current state".
- The version is always there. "Last checked" is left out when the service is unavailable, because no report arrived.
- The time is shown in UTC on a 24-hour clock, so the server and browser write the same text. It comes from a shared helper in the page's language.
- Version and time use `font-number`. All sentences are paragraphs in the body font.

**Structure and accessible names**

- One `main` holds one `h1`, the introduction, the message, the region, the details, and the button. The message has a bold paragraph as its title, not a heading.
- The region is a `section` named by its `h2`. Parts and states are a description list (`dl`), and so are the version and time. The time is a `time` element.
- Icons are decorative and hidden from screen readers, because the text beside them says the same.

**Refreshing**

- The old result stays visible while the button shows "Checking…". Nothing else moves or flashes.
- The button keeps keyboard focus. While busy it has `aria-disabled="true"`, not `disabled`, and ignores more presses. Its width does not change with its text.
- The loading icon turns, except when the visitor asks for reduced motion.
- One visually hidden element with `role="status"` is always on the page and is empty at first. A refresh writes "Checking…" into it, then "Everything is working" or the title of the message. An unchanged result is announced too. After a refresh, the message title is therefore on the page twice: once visible, once in this element.

**Look**

- The content is one column, at most 640 px wide. At 320 px the details and button stack, and the button fills the width. A long state moves below the name of its part.
- The button uses `primary`, at 85% on hover, and `secondary` while busy. The focus ring is 2 px of `ring` with a 2 px gap.
- Icons are from [Lucide](https://lucide.dev) 1.96.0, under the ISC licence, with some from Feather under MIT: `circle-check`, `circle-x`, `circle-question-mark`, `triangle-alert`, `refresh-cw` and `loader-circle`. They come from the package `@lucide/svelte`, the icon set of shadcn-svelte, so that nobody draws or maintains icons by hand.

### Base page

The design is on the page **Base page** in the Penpot file `lights-out`. It shows the base page with the status page in it, the skip link, and the error pages at 1280 and 320 px in light and dark mode. It also shows the button, link, message and card with their states, and the browser icon. Three samples have text that is about 40% longer, and one has text at 200%. Light boards use the design tokens, and dark boards hold a copy of the dark colours.

| Message key | English text | Where |
|---|---|---|
| `layout_skip` | Skip to content | Skip link |
| `layout_support` | Questions or problems? | Footer, before the support address |
| `layout_licences` | Licences | Footer, a link after the support address to `/licences/third-party.txt` |
| `layout_version` | Version {version} | Footer |
| `home_title` | Welcome to {productName} | `h1` of the start page |
| `error_page_title` | {title} - {productName} | Browser title of an error page |
| `error_page_not_found_title` | Page not found | `h1`, unknown page |
| `error_not_found` | We could not find what you are looking for. | Text, unknown page |
| `error_page_unexpected_title` | This page cannot be shown | `h1`, unexpected error |
| `error_internal_error` | Something went wrong on our side. Please try again in a moment. | Text, unexpected error |
| `error_page_reference` | If you write to us, please add this reference: | Before the trace ID |
| `error_page_connection_title` | No connection | `h1`, lost connection |
| `error_page_connection_text` | We cannot be reached right now. Please check your internet connection and try again. | Text, lost connection |
| `error_page_announcement` | {title}. {text} | Announced when an error page replaces a page |
| `error_page_home` | Go to the start page | Link that looks like a button |
| `error_page_retry` | Try again | Button |
| `error_page_retrying` | Trying again… | Busy button, and announced |

The product name and support address are settings, not messages. The address is a `mailto:` link.

**Structure**

- The order is: skip link, `header`, `main`, `footer`. The layout owns the only `main`. Each page has one `h1`, and its sections use `h2`.
- The browser title of `/` is the product name.
- The header holds one link to `/` with the mark, which is hidden from screen readers, and the product name. The product name is not a heading.
- The skip link is the first thing that Tab reaches and is visible only with focus. It lies over the header, 8 px from the top, and looks like the main button. It leads to `main`, which has an `id` and `tabindex="-1"`.
- One visually hidden element with `role="status"` belongs to the layout and is always there, empty at first. It stands outside `main`. Pages write their announcements into it, so there is never a second one.
- The status page has only its own content: `h1`, introduction, message, parts, details with version, and button. `main` with its outer spacing, the hidden status element and the product name come from the layout.

**Sizes**

- The page is at least as high as the window, and the footer stays at the bottom. The header does not stay on screen while scrolling.
- The header is 64 px high with a 1 px `border` line below it. The footer has the same line above it, with 20 px of space above and below its text, or 16 px on small screens.
- Side spacing is 16 px, and 32 px from `sm`. `main` has 32 px above and below, and 64 px from `sm`.
- Status and error pages use one centred column of at most 640 px. A later page may be wider. Gaps between blocks are 24 px, and 32 px from `sm`.
- Below `sm`, the footer stacks and buttons fill the width.
- Text sizes, spacing and the least height of controls are in `rem`, with no fixed heights. Headings, the support address and the trace ID may break inside a word, and button text may wrap. At 320 px with 200% text, nothing scrolls sideways.

**Error pages**

| Kind | When | Next step |
|---|---|---|
| Unknown page | Status 404 | "Go to the start page" as the main button |
| Lost connection | The browser cannot reach the web app | "Try again" as the main button |
| Unexpected error | Everything else | "Try again" as the main button, "Go to the start page" as the second |

- The server adds the trace ID to every error, also to one that it does not log, such as a wrong method. The page shows it as small text in `font-number`, except on the unknown page. A lost connection never has one.
- "Try again" loads the data of the same address again. While busy it works like the refresh button: it keeps its focus and width, and ignores more presses.
- When a refresh ends in an error page, because the connection is lost or the server fails, the refresh button disappears. Focus then moves to "Try again", and the title and text are announced.
- Trying again announces "Trying again…". If it fails, focus stays and the title and text are announced again. If it works, focus moves to the `h1` of the page, which has `tabindex="-1"`.
- When a refresh ends in the unknown page, which has no button, focus moves to its `h1`.
- Focus is not moved when an error page is the first page that loads. After a link, SvelteKit handles focus as for every page.

**Shared parts**

| Part | Look and states |
|---|---|
| Button, main | `primary`, 85% on hover, 75% while pressed. At least 44 px high. |
| Button, second | `card` with an `input` border, `muted` on hover, `secondary` while pressed |
| Button, disabled | `muted` with `muted-foreground` text and a dashed `input` border; uses `disabled` |
| Button, busy | `secondary`, turning `loader-circle` and its own text; `aria-disabled="true"`, not `disabled`. The width is always that of the longer text. |
| Link | `primary` and always underlined; the line is 2 px on hover; `foreground` and 2 px while pressed. At least 24 px high. The product name is underlined only on hover and while pressed. |
| Message | `card` with a border and icon in the colour of its kind, a bold paragraph as optional title, and text. Information: `info`, `primary`. Success: `circle-check`, `success`. Warning: `flag`, `warning`. Error: `triangle-alert`, `destructive`. |
| Card | `card` with a `border` line, 6 px corners and 16 px of space inside. It is not a control and has no hover, focus or pressed state. |

- Everything that takes focus has a ring of 2 px in `ring` with a 2 px gap.
- An action is a `button`. Something that leads to another page is a link, even when it looks like a button.
- A message has no role of its own. The layout's status element announces it when needed.

**How it gets its data**

- The product name, support address and version are public settings, and the layout reads them in a universal `+layout.ts`. With a server `load` there, SvelteKit would ask the unreachable server again for the error page and end at the browser's own offline page.
- `handleError` gives the error page what it needs through `App.Error`: the server adds the trace ID, and `hooks.client.ts` the code `service_unavailable` when the web app cannot be reached. Neither passes on a message text. The page never shows SvelteKit's own `message`, because an answer from a proxy skips both hooks.
- When not even the layout can be rendered, SvelteKit's own plain `error.html` shows the fixed text "Something went wrong". This one text is on purpose not from the translation files (FR-011), because the page must work when everything else fails.

**Browser icon**

- `apps/web/static/favicon.svg` shows four start lights: three lit ones form an L, and the one that is out forms an O. Blue stands out on light tabs, and the lighter edge on dark tabs.

### Separate copies

`setup.ts` writes `.instance.env` once for each checkout. It is ignored by git and does not match `.worktreeinclude`, so a new worktree never copies another checkout's ports. The rules are in [contracts/configuration.md](./contracts/configuration.md).

### Tests

| Kind | Where | Owner | How it stays separate |
|---|---|---|---|
| Unit tests of the web app, packages and scripts | Next to the code | the code's owner | No network |
| API unit and integration | `LightsOut.Api.Tests` | developer | Testcontainers picks a free port |
| API acceptance | `LightsOut.Api.AcceptanceTests` | QA | Testcontainers picks a free port |
| Commands, setup and checks | `tests/e2e/tooling` | QA | Mostly temporary copies of the project with their own ports |
| Browser and accessibility | `tests/e2e/browser` and `outage` | QA | Own Compose project and test ports for each checkout |

- Browser tests run against their own copy of the stack, so stopping its database never touches the developer's. Tests that stop a service run alone, after the others.
- The stopped-API test uses a second web server whose API address has nothing listening. The test language is off there, which also proves that it can be refused.
- Error tests need endpoints that fail on purpose. They exist only inside the test host, never in the product.

### Checks on pull requests

This feature writes the GitHub Actions workflow `.github/workflows/checks.yml`. Its seven jobs run at the same time. The first six call the documented command `vp run verify:<job>`.

| Job | Catches |
|---|---|
| `web` | Format, lint, colours written directly in components, types, unit tests, build and page size |
| `api` | Format, analyzer warnings, build, tests with a real database |
| `browser` | Browser and accessibility tests of the pages, also with a stopped service. Two runners each take a part: `vp run verify:browser --shard=1/2` and `2/2`. The tests with a stopped service run after the others, in a run of their own, because Playwright does not shard a project that others depend on. |
| `tooling` | Tests of the commands, setup and these checks. They are slow, because they install and start copies of the project, so three runners each take a part: `vp run verify:tooling --shard=1/3` to `3/3`. A test tagged `@alone` measures times, so it runs after the others with no tooling test beside it; it is in part 1. Its steps run only when a file that these tests cover changed in a commit of the pull request, when the pull request goes into `main`, or when git cannot tell; the job always reports ([004, checks](../004-technical-cleanup/contracts/checks.md), which lists the covered files). |
| `generated` | Outdated OpenAPI file, API client, tokens, test language or licence texts, and database model changes without a migration |
| `secrets` | Secrets, using Gitleaks |
| `release-source` | A pull request into `main` from any branch except `develop` |

The jobs are required checks in the GitHub ruleset for `develop` and `main`. Branches must also be up to date before they are merged into `develop`, which exposes two conflicting database changes. `docs/decisions/0003-merge-rules.md` has the exact rules. A person confirms every change to them first.

### Claude Code

The agents and skills are in `.claude/`, with a hook that refuses commits on `develop` and `main`. Their tools are Chrome DevTools and Penpot in `.mcp.json`, and GitHub through the `gh` command with each person's own login. This feature adds what depends on the commands:

- the filled command table in `CLAUDE.md`
- a hook that formats each edited file, and a `Stop` hook that runs the fast checks
- a deny rule for edits in `packages/api-client/src/generated/`

The hooks for formatting and checks are Node scripts in `.claude/hooks/` that read Claude Code's JSON from standard input ([documentation](https://code.claude.com/docs/en/hooks)):

- **`format-file.ts`** runs after an edited or written file (`tool_input.file_path`) and formats only that file, with the project's own formatters; in C# files, only the white space. Files outside the project, generated files, files that Git ignores and unknown types stay as they are. It never blocks: a file that cannot be formatted, for example because it is half written, ends with exit code 0. All worktrees of this repository belong to the project too, also those of agents in `.claude/worktrees/`, although Git ignores that folder: a file there is formatted with the settings of its own worktree.
- **`fast-checks.ts`** runs when the main session wants to finish. It runs `vp run verify:fast`. When that fails, it ends with exit code 2 and the end of the output on standard error, so Claude continues and can fix it.
  - With `stop_hook_active`, it ends with 0 at once, so it can never cause an endless loop.
  - While another agent of the session still works (`background_tasks` has an entry of type `subagent`, `teammate` or `workflow`), it ends with 0 at once, because the work is not finished and the agent uses the same folders.
  - When no file's content changed since the checks last passed, it ends with 0 at once. Committing what passed is therefore no change. What it remembers is not in Git.
  - Without installed packages, or after 285 seconds, it gives up with exit code 1, which lets the session finish and shows why.
  - It checks the folder the session started in. Agents in worktrees run the checks themselves before they commit.

## Dependencies

Exact versions are locked in `pnpm-lock.yaml`, `Directory.Packages.props` and NuGet lock files. All are free to use; their licences are checked when they are added.

| Dependency | Why it is needed |
|---|---|
| `vite-plus` 1.11.1 | The constitution's frontend toolchain: Vite, Vitest, Oxlint, Oxfmt and tasks. `vite` stands for the Vite inside it, `@voidzero-dev/vite-plus-core`. |
| `svelte`, `@sveltejs/kit` 3.7.0, `@sveltejs/adapter-node` 6.0.8 | Web app |
| `@sveltejs/vite-plugin-svelte` 7.4.0, `@types/node` 26.6.12 | Required by SvelteKit, and Node types for the scripts; both come with the SvelteKit template |
| `typescript` 6.0.3, `svelte-check` 4.8.2 | Type checks, including `.svelte` files |
| `eslint` 10, `eslint-plugin-svelte`, `typescript-eslint` | Svelte rules that Oxlint does not have |
| `tailwindcss` and `@tailwindcss/vite` 4.3.5, `shadcn-svelte` 1.8.2 | Component base from the constitution; the Vite plugin turns the classes into CSS during the build |
| `@lucide/svelte` 1.96.0 | Icons of the status page and later screens, the set that shadcn-svelte uses; ISC, some icons MIT |
| `@fontsource-variable/exo-2`, `@fontsource-variable/sofia-sans` 5.3.1 | Free fonts from Google Fonts, served by our own app. Their licence (OFL 1.1) is recorded in `docs/licences.md` before use. |
| `@inlang/paraglide-js` 3.5.1, `@inlang/plugin-message-format` 4.6.4 | Translations. The plugin reads the message files; without it, Paraglide downloads the same plugin from a CDN during each build. |
| `@hey-api/openapi-ts` 0.99.0, `zod` 4 | Generated client and validation rules |
| `@playwright/test`, `@axe-core/playwright` | Browser and accessibility tests |
| `js-yaml` 4.2.0 | The test of the pull request workflow reads `checks.yml`; MIT, and already installed for Hey API |
| `Microsoft.AspNetCore.OpenApi`, `Microsoft.Extensions.ApiDescription.Server` | OpenAPI file written by the build |
| `Npgsql.EntityFrameworkCore.PostgreSQL` 10.0.4, `dotnet-ef` and `Microsoft.EntityFrameworkCore.Design` 10.0.16 | Database access and migrations. The tool needs the Design package, which is used only during development and is not part of the published API. `Microsoft.EntityFrameworkCore.Relational` is pinned to the same version, because Npgsql asks for an older one. |
| `xunit.v3`, `Testcontainers.PostgreSql`, `Microsoft.AspNetCore.Mvc.Testing` | API tests with a real database |
| PostgreSQL 18.7, Mailpit 1.35.1, Gitleaks 8.30.1 (containers) | Database, local mail, secret check |

Not added yet: `tailwind-variants`, `clsx` and `tailwind-merge` (with the first component copied from shadcn-svelte that uses them), TanStack (002, with the first form), an email library (002, with the first email), OpenTelemetry (trace IDs already work without it).

## Risks

| Risk | Answer |
|---|---|
| By default, `vp check` skips the format of `.svelte` files without saying so | `fmt.svelte` is on in `vite.config.ts`. ESLint and `svelte-check` find the Svelte mistakes that Oxlint does not. |
| Hey API is below 1.0 and may change between minor versions | The exact version is locked and its output is committed, so an update shows as a diff. |
| Building the OpenAPI file runs the API's startup code | Checks of required settings are skipped in that mode. The build must work without a database. |
| The web server does not compress the HTML of pages that it makes on request | Small today, 5 to 10 KB. The proxy of the first deployment must compress it, before data pages send large tables. |

## Complexity Tracking

| Exception | Why it is needed | Simpler option that was rejected |
|---|---|---|
| Principle VII: the text "Something went wrong" on SvelteKit's own plain error page is fixed in `apps/web/src/lib/errors.ts` | The page appears only when not even the layout can be shown. It must work when everything else fails, so it depends on nothing. | A message from the translation files. It would follow the rule, but it needs the translation code while the app is already failing. |
