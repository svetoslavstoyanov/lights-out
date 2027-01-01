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
| [Performance](docs/performance.md) | The limits for downloads, memory and frame time, and how they are measured |
| [Decisions](docs/decisions/) | Important technical decisions, with their reasons |
| [Licences](docs/licences.md) | Every external dataset, asset and copied code, with its licence |

## How a feature is built

```mermaid
flowchart LR
  S[Spec] -->|human approves| P[Plan] --> T[Tasks]
  T --> D[Design in Penpot] --> Q[Acceptance tests] --> B[Build] --> C[QA check and review]
  C -->|problems become tasks| B
  C -->|human merges| M[develop]
```

[Spec Kit](https://github.com/github/spec-kit) gives Claude Code one command for each step. Start `claude` in this folder and type them in this order. Each one writes files in `specs/<feature>/`, and the next one reads them.

| Step | Type in Claude Code | Result |
|---|---|---|
| 1 | `/speckit-specify <what the player gets, and why>` | `spec.md`. A person approves it. |
| 2 | `/speckit-plan` | `plan.md`, with the research, data model and contracts |
| 3 | `/speckit-tasks` | `tasks.md`, where each task names the agent that does it |
| 4 | `/speckit-implement` | The tests and the code, built task by task |

For each user story, the work has the same order: design in Penpot, acceptance tests that fail, the build, and a QA check.

After step 4, QA runs every test and checks the app in a browser, and the code reviewer reads the change. Problems go back to the owner as new tasks. Then a person reads the pull request and merges it.

## Agents

Each task in `tasks.md` names its owner. The agents are defined in [`.claude/agents/`](.claude/agents/).

| Agent | Task tag | Does |
|---|---|---|
| `developer` | `[DEV]` | API, database, frontend logic, data loading, game rules and physics, test-first |
| `designer` | `[DESIGN]` | Penpot designs, design tokens, components, page layouts and 3D visuals |
| `qa` | `[QA]` | Acceptance, browser and accessibility tests before the code, then full test runs and bug reports |
| `code-reviewer` | — | Reviews finished work for quality, security, performance and simplicity, without editing files |

In `/speckit-implement`, the main session gives each task to its agent. You can also ask for one task yourself: "Use the developer agent for T073 in `specs/001-project-setup/tasks.md`."

Three hooks in [`.claude/settings.json`](.claude/settings.json) help every session. One refuses commits on `develop` and `main`. One formats each file that Claude edits. The last one runs `vp run verify:fast` before Claude finishes. When a check fails, Claude continues and fixes it.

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

### Several copies at once

A [Git worktree](https://git-scm.com/docs/git-worktree) is a second folder of the same repository, with its own branch. Each worktree has its own ports and its own database, so several copies can run and test at the same time.

**Agents** make their worktrees themselves. Tasks marked `[P]` in `tasks.md` do not depend on each other, so Claude Code starts one agent for each of them, in `.claude/worktrees/`. Each agent installs everything there, does its task and commits. The main session merges the branch and removes the worktree.

**You** can work in a second copy too. This makes one next to this folder and starts it:

```bash
git worktree add ../lights-out-second -b try/second
cd ../lights-out-second
node scripts/setup.ts
vp run start
```

Setup makes a new `.env` there. Your own changes to `.env` and your `.env.local` are not copied, so copy them yourself if you need them.

When you no longer need the copy, stop it with Ctrl+C. Then stop its services and remove the folder:

```bash
vp run stop
cd ../lights-out
git worktree remove ../lights-out-second
```

The branch `try/second` stays, and so do the stopped containers and the data in Docker. Their names start with the `INSTANCE_NAME` in the copy's `.instance.env`. `git worktree list` shows every copy.

## Commands

All commands run from the repository root. The project is developed and tested on Linux.

| Task | Command |
|---|---|
| Install everything | `node scripts/setup.ts` |
| Start everything | `vp run start` |
| Stop the local services, keep the data | `vp run stop` |
| All checks, also those that a pull request may leave out | `vp run verify` |
| One group of checks | `vp run verify:web`, `verify:api`, `verify:browser`, `verify:tooling`, `verify:generated` or `verify:secrets` |
| Fast checks: format, lint, types and unit tests | `vp run verify:fast` |
| Fix formatting | `vp run format` |
| Unit tests, or one file | `vp run test:unit`, `vp run test:unit <file>` |
| API tests, or one test | `vp run test:api`, `vp run test:api --test <name>` |
| API tests with the logs of every test, not only of failed ones | `vp run test:api --output Detailed` |
| Tests of the app's pages, about one minute | `vp run test:e2e browser outage` |
| All browser tests with the slow ones of the commands, or one file | `vp run test:e2e`, `vp run test:e2e <file>` |
| Generate the API client, token CSS, test language and licence texts | `vp run generate` |
| Database: add a change | `vp run db:add <Name>` |
| Database: apply changes | `vp run db:apply` |
| Database: delete everything and start again | `vp run db:reset` |
| Empty `.tmp/`, the folder for temporary files | `vp run clean` |

Run `vp run generate` after a change to an endpoint or model of the API, `packages/tokens/tokens.json` or `apps/web/messages/en.json`, or when the web app uses another package or version, and commit what it changes. Never edit the generated files by hand: `apps/api/openapi/v1.json`, `packages/api-client/src/generated/`, `packages/tokens/tokens.css`, `apps/web/messages/en-XA.json` and `apps/web/static/licences/third-party.txt`.

All checks, the API tests and the browser tests need Docker. The browser tests use their own copy of the app and its database, so they can run while you work.

## Licence

[MIT](LICENSE). Third-party code, data and assets keep their own licences, listed in [docs/licences.md](docs/licences.md).
