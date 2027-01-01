# Research: Project Setup

**Date**: 2026-12-24 | **Plan**: [plan.md](./plan.md)

Versions were read from the npm, NuGet, Node.js, Docker Hub and GitHub registries on this date. Points marked **Proven by** first rested on reasoning or incomplete documentation, and now have a test.

## 1. Runtime versions

- **Decision**: Node 26 LTS (26.15.1), pnpm 12.30.1, .NET 10 with 10.0.x packages, PostgreSQL 18.7.
- **Rationale**: Node 26 is the newest LTS line and is inside Vite+'s supported range. The constitution fixes .NET 10, so packages stay on their newest 10.0 release although 11 exists.
- **Alternatives considered**: Node 24 is also LTS but ends sooner. .NET 11 would need a constitution change.
- **Note**: The PostgreSQL 18 image keeps its data in a different folder than 17. The volume is mounted at `/var/lib/postgresql`. **Proven by** the restart test in `tests/e2e/tooling/us1-database.spec.ts`.
- **Sources**: [Node.js releases](https://nodejs.org/dist/index.json), [vite-plus on npm](https://www.npmjs.com/package/vite-plus), [postgres image](https://hub.docker.com/_/postgres)

## 2. Frontend toolchain

- **Decision**: Make the workspace first, then create `apps/web` with `vp create svelte`. Keep format and lint rules in the root `vite.config.ts`.
- **Rationale**: The `svelte` template runs `sv create` and then moves the project to Vite+. In a monorepo, `vp check` uses the root rules for every package.
- **Alternatives considered**: `sv create` followed by `vp migrate` is the documented fallback.
- **Proven on 2026-12-24** with one badly formatted and one faulty component, on Vite+ 1.11.1:
  - Formatting: by default `vp check` skips `.svelte` files without saying so. With `fmt.svelte: true` in the root `vite.config.ts` it reports them, and `vp fmt` formats script, markup and styles. It needs `svelte` in the root `package.json`. Prettier is therefore not added.
  - Linting: Oxlint checks only the script part of a component, so it found `debugger` but no Svelte mistakes. ESLint found the unused variable, `{@html}` and the missing `{#each}` key. `svelte-check` found the missing `alt`, the old event syntax and the variable without `$state`. All three are needed.
- **Sources**: [Create](https://viteplus.dev/guide/create#template-sources), [Monorepo](https://viteplus.dev/guide/monorepo), [Check](https://viteplus.dev/guide/check)

## 3. TypeScript 6 instead of 7

- **Decision**: TypeScript 6.0.3. Type checks run through `svelte-check` and `tsc`. The type check built into `vp check` stays off.
- **Rationale**: `typescript-eslint` 8.77 accepts TypeScript below 6.1 only. `svelte-check` calls its TypeScript 7 support experimental. Vite+ bundles tsrs, a Rust port of the TypeScript 7 checker, so turning it on would check the same code with two different compilers.
- **Alternatives considered**: TypeScript 7.1 is faster, but this project is small and would lose ESLint for TypeScript inside Svelte files.
- **Look again when**: `typescript-eslint` supports 7.
- **Sources**: [typescript-eslint on npm](https://www.npmjs.com/package/typescript-eslint), [svelte-check readme](https://unpkg.com/svelte-check@4.8.2/README.md)

## 4. Commands

- **Decision**: `node scripts/setup.ts` installs everything. All other commands are `package.json` scripts started with `vp run <name>`.
- **Rationale**: Setup must work before any package is installed, so it needs only Node. Vite+ runs simple commands without a shell, so they behave the same on every system. Anything longer is a Node script instead of bash.
- **Alternatives considered**: Make and bash scripts do not work the same on Windows.
- **Sources**: [Run](https://viteplus.dev/guide/run)

## 5. Local services and start

- **Decision**: Docker Compose runs PostgreSQL and Mailpit. `vp run start` checks tools, settings and ports, waits for the containers, applies migrations, then runs the API with `dotnet watch` and the web app with Vite.
- **Rationale**: The database runs only in Docker, in development, tests and later production, so nobody installs PostgreSQL. Running both apps on the host during development gives the fastest reload and simple debugging. Checking first allows one clear message about what is missing.
- **Towards production**: Everything will be served through Docker Compose, as the constitution says. The apps take all settings from the environment and log to standard output, so they fit into containers unchanged. Their images come with the first deployment after 002, because the spec leaves production hosting out of this feature.
- **Alternatives considered**: Running everything in containers makes file watching slow on Windows and macOS. .NET Aspire adds a second way to configure the same things.
- **Sources**: [Mailpit](https://github.com/axllent/mailpit/releases)

## 6. Several copies at once

- **Decision**: Setup writes `.instance.env` with ports and names for this checkout. The main checkout prefers fixed, easy ports. A worktree gets a block of ten ports between 20000 and 29999, chosen from its path and moved on if another worktree or program has it.
- **Rationale**: `.worktreeinclude` copies `.env` and `.env.*` into each worktree. Ports in those files would clash. SvelteKit also reads `.env` and `.env.local` by itself. A name outside that pattern avoids both. The range stays below the ports that Linux, macOS and Windows normally give to programs automatically.
- **Alternatives considered**: Random ports on each start would make addresses change all the time. Choosing them by hand breaks "without manual steps".
- **Sources**: [SvelteKit environment variables](https://svelte.dev/docs/kit/environment-variables), `.worktreeinclude`

## 7. Settings

- **Decision**: The web app declares its settings in `src/env.ts` with Zod rules. The API binds them to options classes that are checked at startup.
- **Rationale**: SvelteKit 3 replaces the old `$env` modules with declared variables, and refuses to start when one is wrong. Both apps then name the missing setting.
- **Alternatives considered**: `$env/*` is deprecated in SvelteKit 3.
- **Sources**: [SvelteKit environment variables](https://svelte.dev/docs/kit/environment-variables)

## 8. From API model to web app

- **Changed in 004**: Controllers replaced the Minimal API endpoints, and the web app writes the lengths and patterns by hand: [0007](../../docs/decisions/0007-api-structure.md).
- **Decision**: Minimal API endpoints with typed results. The build writes `apps/api/openapi/v1.json`, and Hey API creates types, Zod rules and functions using its Fetch client. Responses are validated with the generated rules. All generated files are committed.
- **Rationale**: This is the framework's own OpenAPI support. A renamed field changes the types, so the web app stops compiling. `generate` runs again in CI, and any change in the generated files, including a new file that was never committed, fails the check.
- **Alternatives considered**: Swashbuckle and NSwag add a dependency for something built in. Asking a running API for the file makes generation slower and depend on a database.
- **Detail**: The build starts the app's entry point with a mock server. Startup recognises this by the entry assembly's name and skips checks of required settings. The document must hold nothing that changes between machines, such as a server address. Its title is the neutral "Game API", because the product name is a setting.
- **Sources**: [Generate OpenAPI documents](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/openapi/aspnetcore-openapi?view=aspnetcore-10.0), [Hey API SDK](https://heyapi.dev/docs/openapi/typescript/plugins/sdk), [Zod](https://heyapi.dev/docs/openapi/typescript/plugins/zod/v4), [Fetch client](https://heyapi.dev/docs/openapi/typescript/clients/fetch)

## 9. Error format

- **Decision**: `application/problem+json` with `status`, `code`, `traceId` and optional `errors`. The standard `title` and `detail` texts are removed.
- **Rationale**: The format is a known standard and ASP.NET Core can fill it for exceptions, empty error answers and validation in one place. Removing the texts makes it impossible to show them to players by accident.
- **Alternatives considered**: A completely custom format would need its own handling in each of those places.
- **Proven by** `ApiErrorTests.cs`, with endpoints that exist only in the test: validation errors pass through the same customisation.
- **Sources**: [Handle errors in APIs](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/error-handling-api?view=aspnetcore-10.0), [Minimal APIs](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/minimal-apis?view=aspnetcore-10.0)

## 10. Status answer

- **Decision**: `GET /api/v1/status` answers 200 while the API itself works, even when the database does not.
- **Rationale**: The request succeeded, and the answer is the report. The page can then tell "database down" from "API down".
- **Alternatives considered**: 503 is useful for load balancers, not for this page. A separate health check for hosting can come with the first deployment.

## 11. Following one request

- **Decision**: Use the W3C `traceparent` header. The web server creates it, and ASP.NET Core reads it without extra packages. Both write JSON logs containing the trace ID.
- **Rationale**: It meets FR-013 with a standard and no new dependency. OpenTelemetry can use the same header later.
- **Alternatives considered**: A custom `X-Request-Id` header needs code on both sides.
- **Sources**: [SvelteKit hooks](https://svelte.dev/docs/kit/hooks)

## 12. Translations and the test language

- **Decision**: Paraglide with `en` as the base and `en-XA` as the test language. `generate` makes `en-XA.json` from the English texts by adding accents and length. The server accepts `en-XA` only when `ENABLE_TEST_LANGUAGE` is true, and the list of languages for players never contains it.
- **Rationale**: Text that stays unaccented in the test language was not translated, and the longer text shows layout problems. Its messages are English, so testers can read them.
- **Alternatives considered**: A second real language would need a translator and might be mistaken for a supported one.
- **Sources**: [Paraglide readme](https://www.npmjs.com/package/@inlang/paraglide-js)

## 13. Shared look

- **Decision**: `packages/tokens/tokens.json` is the source. `generate` makes CSS variables for light and dark mode from it, and Tailwind and shadcn-svelte use those variables. Headings, numbers and lap times use Exo 2. Body text and tables use Sofia Sans. Both are served by the web app from the Fontsource packages.
- **Rationale**: A mobile app must be able to reuse the design values unchanged, and it cannot read CSS. Both fonts are on Google Fonts under the free SIL Open Font License 1.1. Exo 2 has a technical, sporty shape, and Sofia Sans is easy to read in small sizes. Both have digits of equal width, so a running lap time does not jump. Both include Cyrillic, so languages such as Bulgarian need no new font. Serving them ourselves avoids sending players' addresses to Google and works offline.
- **Alternatives considered**: CSS as the source is simpler but works only on the web. Saira and Barlow Condensed also look like racing but have no Cyrillic. Chakra Petch has neither Cyrillic nor digits of equal width.
- **Sources**: [shadcn-svelte for SvelteKit](https://www.shadcn-svelte.com/docs/installation/sveltekit), [Exo 2](https://fonts.google.com/specimen/Exo+2), [Sofia Sans](https://fonts.google.com/specimen/Sofia+Sans)

## 14. Database changes

- **Decision**: EF Core migrations, starting with an empty one. CI runs `dotnet ef migrations has-pending-model-changes`, and branches must be up to date before merging.
- **Rationale**: Two pull requests that change the model both edit the model snapshot, so git reports a conflict. If git can combine them, for example two columns in different tables, the check compares the model with the combined migrations, and nothing is wrong when they match.
- **Alternatives considered**: SQL files with a separate tool give more control but repeat the model by hand.
- **Sources**: [Managing migrations](https://learn.microsoft.com/en-us/ef/core/managing-schemas/migrations/managing)

## 15. Mail

- **Decision**: Mailpit catches all local mail. A tooling test sends a message with Node built-ins to the Mailpit that developers use, and finds it there. The product's email code arrives with 002.
- **Rationale**: It proves FR-012 without a library that nothing uses yet.
- **Alternatives considered**: Adding an email library now would be code without a feature.

## 16. Tests

- **Decision**: Vitest, xUnit v3 with Testcontainers, and Playwright with axe using the WCAG 2.0, 2.1 and 2.2 A and AA rule sets.
- **Rationale**: A real PostgreSQL finds problems that an in-memory replacement hides. Testcontainers uses free ports, which also suits parallel worktrees.
- **Limit**: axe finds only part of all accessibility problems. QA also checks keyboard use, and both colour modes.
- **Sources**: [axe-core rule sets](https://github.com/dequelabs/axe-core/blob/develop/doc/API.md)

## 17. CI and merge rules

- **Decision**: GitHub Actions with parallel jobs that call the local commands. Actions are pinned to a commit. Gitleaks runs from its container. The jobs become required checks in the existing ruleset.
- **Rationale**: The repository is public, so rulesets are available. The ruleset for `develop` and `main` currently requires a pull request but no checks. GitHub cannot limit which branch is merged into `main`, so a small job does that.
- **Detail**: Vite+ advises an exact version of `setup-vp`, because its `v1` tag gets no more updates.
- **Alternatives considered**: One long job is simpler but slower and hides later failures behind the first.
- **Sources**: [Vite+ CI](https://viteplus.dev/guide/ci), [Ruleset rules](https://docs.github.com/en/repositories/configuring-branches-and-merges-in-your-repository/managing-rulesets/available-rules-for-rulesets), [Gitleaks](https://github.com/gitleaks/gitleaks/releases)
