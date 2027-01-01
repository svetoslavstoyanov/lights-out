# Lights Out Constitution

Lights Out is a browser racing game about open-wheel racing: practice, qualifying, races, car setup and data analysis across a season.

| Use | Value |
|---|---|
| Product name | Lights Out |
| Repository | `lights-out` |
| Assets repository | `lights-out-assets` |
| Frontend packages | `@lights-out/*` |
| .NET namespaces | `LightsOut.*` |
| Planned domain | `lights-out.party`, not yet confirmed |

## Core Principles

### I. Spec First

- Every feature starts with a specification in `specs/`. No feature code is written before its spec, plan and tasks exist.
- Specs describe what the player gets and why. Technology choices belong in the plan.
- Open questions are marked `NEEDS CLARIFICATION` and resolved before planning.
- If the code has to differ from the spec, the spec is updated in the same pull request.
- Flows, states and data models are drawn in Mermaid inside Markdown files.

### II. Small, Tested Slices

- Work is built in thin slices that run end to end. Write no more than about 100 lines before running tests.
- Every feature has automated tests. Each rule is tested once. API tests check what a caller of the API gets. Unit tests cover only logic that an API test cannot reach or would be slow to cover. Browser tests cover the main path and main error of each user story, and one accessibility check of each page. Edge cases may be left out and listed for later, except those about security, data protection or permissions. `tasks.md` MUST list test tasks before the implementation tasks they cover.
- Every bug found outside the automated tests first becomes a failing automated test, then a fix.
- Acceptance tests are written from the spec's scenarios before the code they test, by someone other than the person or agent who writes that code.
- Inside each slice, a test that fails comes first, at the level the rules above ask for, then the simplest code that makes it pass.
- Prefer the simplest change that meets the spec. Extra abstraction needs a reason in the plan.
- Commit after each verified slice, with one logical change per commit.
- Change only what the task needs. Record unrelated problems as GitHub issues.

### III. Clean Boundaries

- The simulation package (`packages/sim`) MUST NOT import Three.js, Svelte or browser APIs. It must run in a plain Node test.
- The rendering package (`packages/engine`) MUST NOT import Svelte or make API calls.
- Svelte components show state and collect input. They contain no racing, scoring or budget rules.
- Packages depend on each other only through their public exports, never in a circle.
- A new client, such as a mobile app, must be able to reuse the simulation, API client and design tokens unchanged.

### IV. A Simulation We Can Verify

- The simulation runs on a fixed time step that does not depend on the frame rate.
- The same build, starting state and inputs MUST give the same result in automated tests.
- Car behaviour is checked against real reference data. Each spec states its allowed difference.
- Car, tyre and track values live in versioned data files, not in code.
- Every driven lap is recorded, together with the car setup, simulation version and track version that produced it.
- A feature that adds a simulated value also adds it to the recorded telemetry, in the same pull request.
- Bots follow the same car, tyre and fuel rules as players.

### V. Performance Is a Feature

- The target is 60 frames per second on a mid-range laptop in current desktop browsers.
- The exact reference laptop and the limits for frame time, download size and memory are recorded in the first plan and checked from then on.
- A pull request that breaks a limit is not merged unless the limit is changed on purpose, with a written reason.
- The HUD must not trigger page layout work on every frame.

### VI. The Server Protects Shared Data

- The server checks permissions on every request. Hiding a button is not access control.
- The ADMIN role is granted only by an existing admin or a controlled setup step, never through sign-up.
- The server checks every request with its own rules. The browser may repeat them by hand to help the player, but never replaces the server's checks.
- Every admin change is written to an audit log: who, what, when, and the old and new values.
- A social login is linked to an existing account only when both email addresses are verified.
- Race results sent by a browser are treated as claims. The server rejects physically impossible ones.
- Secrets never enter git.

### VII. Ready for Every Language and Player

- No user-facing text is written directly in code. All text goes through translation files from the first commit.
- English is the only language at launch. Adding a language MUST NOT need code changes outside the translation files and the language list.
- Every API error uses one shared format with a stable code. The API never returns text meant for players, and the web app translates the code. Emails use the player's chosen language.
- Dates, numbers and lap times are formatted through shared helpers.
- Menus and data pages work with a keyboard and meet WCAG 2.2 AA. Colour is never the only way information is shown.

### VIII. Our Own Identity

- Teams, drivers, liveries and logos are fictional.
- Real Formula 1 logos, team names, driver names and sponsor names MUST NOT appear in the product, its assets, its domain or its repository names.
- The product name, domain and support address each come from one configuration value. They are never written directly in components, emails or API code.
- The licence of every external dataset and asset is recorded in `docs/licences.md` before it is used.

## Technology and Structure

| Area | Choice |
|---|---|
| Web app | SvelteKit, TypeScript, `adapter-node` |
| Components | shadcn-svelte, with design tokens from `packages/tokens` |
| Forms, data, tables, charts | TanStack |
| Validation | FluentValidation on the server. Zod in the browser: generated types and shapes, handwritten rules |
| API client | Hey API, generated from OpenAPI, using its thin Fetch client |
| Translations | Paraglide, with messages in `apps/web/messages` |
| 3D and physics | Three.js and Rapier |
| Backend | C# on .NET 10 (LTS), REST with OpenAPI, SignalR for live data, controllers, services and repositories in feature folders |
| Database | PostgreSQL |
| Telemetry | Summaries in PostgreSQL, detailed data as compressed files in object storage |
| Accounts | ASP.NET Core Identity with email login, using secure cookies |
| Frontend tools | Node LTS, pnpm, Vite+, `svelte-check`, ESLint for Svelte files |
| Tests | Vitest, Playwright, xUnit |
| Design | Penpot |
| Hosting | Docker Compose on one VPS, with Cloudflare DNS, CDN and R2 |

```text
apps/web            SvelteKit app
apps/api            .NET API and live race hub
packages/sim        car, tyre, fuel, damage and bot rules
packages/engine     Three.js building blocks
packages/ui         Svelte components
packages/tokens     design tokens
packages/api-client generated types, schemas and functions, plus a small fetch setup
tests/e2e           Playwright
specs/              Spec Kit features
docs/               roadmap, decisions, diagrams, licences
```

- Folders and packages are created by the first feature that needs them, not in advance.
- Source 3D files live in the separate assets repository with Git LFS. This repository holds only a manifest with each published file's name, version and hash.
- Generated API code is committed but never edited by hand. CI regenerates it and fails if anything differs.
- Every endpoint declares all its responses, including errors, so that they reach the generated client.
- The API client holds only the base URL, security headers and error conversion. Retries, caching, translations and redirects live elsewhere.
- On the web server, a new API client is created for every request, so that players never share data.
- Beyond the packages listed here, a new one is created only when at least two parts of the project need it.
- The API supports browser cookies now, and its design must leave room for token login from mobile apps.
- Adding a dependency needs a short reason in the plan. Exact versions are locked. Libraries that need a paid licence are not used.
- Important technical decisions are recorded in `docs/decisions/`.

## Workflow and Quality Gates

1. **Spec Kit owns the process:** specify, plan, tasks, implement, converge.
2. **Selected skills from Addy Osmani's agent-skills guide how work is done.** They are copied into `.claude/skills` with their licence and source commit. His spec and planning skills and commands are not used.
3. `develop` is the development branch and `main` is production. Both change only through pull requests.
4. Every feature has its own branch from `develop` and a pull request into `develop`. The feature branch may contain failing acceptance tests until the feature is done. `develop` and `main` never do.
5. A release to production is a pull request from `develop` into `main`, merged by a human.

Work is split between four agents. Each task in `tasks.md` names its owner.

| Agent | Owns | Never |
|---|---|---|
| Developer | API, database, frontend logic, data loading, game rules and physics, with their unit and integration tests | Changes acceptance tests to make them pass |
| Designer | Penpot designs, design tokens, components, page layouts and the 3D scene's visuals | Calls the API or writes game rules |
| QA | Acceptance, browser and accessibility tests, and bug reports | Changes product code |
| Code reviewer | Reviewing quality, security, performance and simplicity before merge | Edits files |

A problem found by QA or the reviewer goes back to the owning agent as a new task. The agent that found it does not fix it.

A pull request can be merged only when:

- [ ] Formatting, linting and type checks pass for the web app and the API
- [ ] Unit, API and browser tests pass
- [ ] Performance limits are met
- [ ] The code reviewer found no open blocker or major problems in quality, security or performance
- [ ] New text is in the translation files
- [ ] The spec, diagrams and OpenAPI file match the code
- [ ] A human has read and approved the change

Agents may write and review code. They may not merge, deploy to production or change this constitution without human approval.

## Governance

- This constitution takes priority over other project rules, including agent instructions.
- Every plan includes a check against these principles. An exception must be written down with its reason and the simpler option that was rejected.
- Changes are made by pull request with a version bump: MAJOR for removing or redefining a principle, MINOR for adding one, PATCH for wording.

**Version**: 2.0.0 | **Ratified**: 2026-12-20 | **Last Amended**: 2027-01-01
