# Lights Out

A browser racing game about open-wheel racing: practice, qualifying, races, car setup and data analysis across a season. Teams, drivers and liveries are fictional.

It is also a public example of spec-driven development with AI agents: every feature is specified, planned and split into tasks with [Spec Kit](https://github.com/github/spec-kit), then built by [Claude Code](https://code.claude.com) agents with set roles.

> **Status:** project setup. The web app, the API and the database start with one command, but no game code exists yet.

## Built with

SvelteKit and Three.js in the browser, a .NET 10 API and PostgreSQL. The full list of choices is in the [constitution](.specify/memory/constitution.md#technology-and-structure).

## Documents

| Document | What it holds |
|---|---|
| [Constitution](.specify/memory/constitution.md) | The rules for everything: principles, technology, workflow and quality gates |
| [Roadmap](docs/roadmap.md) | The features in build order |
| [`specs/`](specs/) | One folder per feature: its spec, plan and tasks |
| [CLAUDE.md](CLAUDE.md) | Working instructions for Claude Code |
| [Licences](docs/licences.md) | Every external dataset, asset and copied code, with its licence |

## How a feature is built

```mermaid
flowchart LR
  S[Spec] -->|human approves| P[Plan] --> T[Tasks]
  T --> D[Design in Penpot] --> Q[Acceptance tests] --> B[Build] --> C[QA check and review]
  C -->|problems become tasks| B
  C -->|human merges| M[develop]
```

1. `/speckit-specify` writes the spec, and a person approves it.
2. `/speckit-plan` writes the plan, and `/speckit-tasks` splits it into tasks.
3. For each user story: design in Penpot, then automated acceptance tests that fail, then the build, then a QA check. Tests are never optional.
4. `/speckit-implement` gives each task to the agent that owns it.
5. QA runs every test and checks the app in a browser, and the code reviewer reviews the change. Problems go back to the owner as new tasks.
6. A person reads the pull request and merges it.

## Agents

Each task in `tasks.md` names its owner. The agents are defined in [`.claude/agents/`](.claude/agents/).

| Agent | Task tag | Does |
|---|---|---|
| `developer` | `[DEV]` | API, database, frontend logic, data loading, game rules and physics, test-first |
| `designer` | `[DESIGN]` | Penpot designs, design tokens, components, page layouts and 3D visuals |
| `qa` | `[QA]` | Acceptance, browser and accessibility tests before the code, then full test runs and bug reports |
| `code-reviewer` | — | Reviews finished work for quality, security, performance and simplicity, without editing files |

The agents use selected skills from [Addy Osmani's agent-skills](https://github.com/addyosmani/agent-skills), copied into `.claude/skills`.

## Branches

- `develop` is the development environment and `main` is production. Both change only through pull requests.
- Each feature has its own branch from `develop` and a pull request into `develop`.
- A release is a pull request from `develop` into `main`, merged by a person.

## Getting started

Install these tools first:

| Tool | Version |
|---|---|
| git | Any |
| [Node.js](https://nodejs.org) | 26 |
| [pnpm](https://pnpm.io/installation) | 12 |
| [Vite+](https://viteplus.dev/guide/) (`vp`) | Any |
| [.NET SDK](https://dotnet.microsoft.com/download/dotnet/10.0) | 10 |
| [Docker](https://docs.docker.com/get-started/get-docker/) with Compose | Any, and it must be running |

Then install everything, and start it:

```bash
git clone https://github.com/svetoslavstoyanov/lights-out.git
cd lights-out
node scripts/setup.ts
vp run start
```

The start command prints the addresses of the web app, the API and the local mail server, which catches every email. Changes to the web app and the API appear without a restart. Ctrl+C stops both. The database and the mail server keep running until `vp run stop`, which keeps the data.

Working with the agents also needs Spec Kit (`specify`), Claude Code and the GitHub CLI (`gh`). This checks that they are in place:

```bash
bash scripts/verify-setup.sh
```

### Settings

Setup creates two files that git ignores. It never changes them again.

| File | Holds |
|---|---|
| `.env` | Shared settings, such as the product name, with safe local values from `.env.example` |
| `.instance.env` | The ports and names of this copy. Each copy has its own, so several can run at once. |

Personal secrets go in `.env.local`. When a setting is wrong or a port is in use, the start command names it and the file to change.

PostgreSQL keeps the login it was first started with. After a change of `POSTGRES_USER` or `POSTGRES_PASSWORD` in `.env`, the database refuses the new one. There are two ways out:

- Put the old login back in `.env`.
- Run `vp run db:reset`. It makes a new database with the new login and **deletes the data**. It asks first.

## Commands

All commands run from the repository root and are the same on Windows, macOS and Linux.

| Task | Command |
|---|---|
| Install everything | `node scripts/setup.ts` |
| Start everything | `vp run start` |
| Stop the local services, keep the data | `vp run stop` |
| All checks, as on a pull request | `vp run verify` |
| One group of checks | `vp run verify:web`, `verify:api`, `verify:browser`, `verify:tooling`, `verify:generated` or `verify:secrets` |
| Fast checks: format, lint, types and unit tests | `vp run verify:fast` |
| Fix formatting | `vp run format` |
| Unit tests, or one file | `vp run test:unit`, `vp run test:unit <file>` |
| API tests, or one test | `vp run test:api`, `vp run test:api --test <name>` |
| Browser tests, or one file | `vp run test:e2e`, `vp run test:e2e <file>` |
| Generate the API client, token CSS and test language | `vp run generate` |
| Database: add a change | `vp run db:add <Name>` |
| Database: apply changes | `vp run db:apply` |
| Database: delete everything and start again | `vp run db:reset` |

Run `vp run generate` after a change to an endpoint or model of the API, `packages/tokens/tokens.json` or `apps/web/messages/en.json`, and commit what it changes. Never edit the generated files by hand: `apps/api/openapi/v1.json`, `packages/api-client/src/generated/`, `packages/tokens/tokens.css` and `apps/web/messages/en-XA.json`.

All checks, the API tests and the browser tests need Docker. The browser tests use their own copy of the app and its database, so they can run while you work.

## Licence

[MIT](LICENSE). Third-party code, data and assets keep their own licences, listed in [docs/licences.md](docs/licences.md).
