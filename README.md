# Lights Out

A browser racing game about open-wheel racing: practice, qualifying, races, car setup and data analysis across a season. Teams, drivers and liveries are fictional.

It is also a public example of spec-driven development with AI agents: every feature is specified, planned and split into tasks with [Spec Kit](https://github.com/github/spec-kit), then built by [Claude Code](https://code.claude.com) agents with set roles.

> **Status:** project setup. No game code exists yet. Feature 001 adds the app, the API and the commands to run them.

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

Required tools: git, Docker, the .NET 10 SDK, Node LTS with pnpm, Vite+ (`vp`), Spec Kit (`specify`), Claude Code and the GitHub CLI (`gh`).

Check that everything is in place:

```bash
bash scripts/verify-setup.sh
```

The commands to install, start and test the project come with Feature 001, in this README and in [CLAUDE.md](CLAUDE.md#commands).

## Licence

[MIT](LICENSE). Third-party code, data and assets keep their own licences, listed in [docs/licences.md](docs/licences.md).
