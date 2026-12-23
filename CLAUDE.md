# Lights Out

A browser racing game about open-wheel racing. SvelteKit and Three.js in the browser, a .NET 10 API, and PostgreSQL. It is built with Spec Kit and Claude Code as a public example of spec-driven AI development.

## Read first

- `.specify/memory/constitution.md`: the rules for everything
- `docs/roadmap.md`: the order of features
- `specs/<current feature>/`: the spec, plan and tasks being worked on

This file only adds working instructions. It does not repeat the constitution.

## Which rules win

1. The constitution
2. The current feature's spec, plan and `tasks.md`
3. This file
4. The skills in `.claude/skills`

- Accessibility target: WCAG 2.2 AA, even where a skill says 2.1.
- Interfaces use shadcn-svelte and the values in `packages/tokens`.
- When a skill points to `references/<file>`, read `.claude/addy/references/<file>`.
- When a skill suggests its own spec or plan document, use the Spec Kit files instead.

## Commands

Feature 001 fills in this table. Until then, ask instead of guessing.
Whenever a command changes, update this table in the same pull request.

Feature 001 also adds to `.claude/settings.json`: a hook that formats each edited file, a `Stop` hook that runs the fast checks before a session may finish, and a deny rule for the generated API code folder.

The commands must also work in a fresh worktree, because parallel agents use them:
- Install works there without manual steps. Gitignored files a worktree needs are listed in `.worktreeinclude`.
- Two worktrees can run the app and tests at once: ports and database names come from settings, not fixed values.

| Task | Command |
|---|---|
| Install everything | |
| Start everything | |
| Run all checks | |
| Unit tests | |
| One unit test file | |
| API tests | |
| One API test | |
| Browser tests | |
| One browser test file | |
| Generate the API client | |
| Database: add, apply, reset changes | |
| Update Addy's skills | `bash scripts/install-addy-skills.sh <commit>` |

## How a feature is built

1. `/speckit-specify` writes the spec. A human approves it.
2. `/speckit-plan` writes the plan.
   - Use `source-driven-development` for every library, version and framework choice, with links in `research.md`.
   - Use `api-and-interface-design` for everything in `contracts/`.
3. `/speckit-tasks` writes `tasks.md`.
   - Every task starts with its owner: `[QA]`, `[DESIGN]` or `[DEV]`.
   - For each user story, tasks follow this order. Skip a step the story does not need.
     1. `[DESIGN]` Penpot screens with their visible text and every state. Small UI changes may skip Penpot.
     2. `[QA]` API acceptance tests from `contracts/`. Mark them `[P]` so they run alongside the design.
     3. `[QA]` Browser and accessibility acceptance tests from the spec and the Penpot design.
     4. `[DEV]` Backend, until the API acceptance tests pass.
     5. `[DESIGN]` components and layout from the design, then `[DEV]` connects the data.
   - Penpot design tasks are never `[P]` with each other: one connected Penpot file serves one agent at a time.
4. `/speckit-implement` builds it.
   - Give each task to the agent named by its owner. The main session coordinates and does not write product code itself.
   - Tasks marked `[P]` do not depend on each other. Run them in parallel, each agent in its own worktree (`isolation: "worktree"`). The agent runs "Install everything" there first.
   - Tasks without `[P]` run one at a time in the main checkout. Read-only work, such as a review or a QA check, may run alongside anything.
   - When a worktree agent finishes, merge its branch into the feature branch in task order, run the fast checks, then remove the worktree and its branch. If a merge conflicts, abort it and run that task again in the main checkout.
   - Until "Install everything" has a command, run only one agent that changes files at a time.
5. When all tasks are done, ask `qa` for a full test run and a browser check against the Penpot design, then ask `code-reviewer` for a review.
   - Every bug QA finds first becomes a failing automated test written by QA, then a fix task for the owner.
6. Problems become new tasks for the owning agent. Repeat steps 4 and 5 until QA and the reviewer find nothing serious.
7. A human reads the pull request and merges it.

## Agents

| Agent | Use for |
|---|---|
| `developer` | `[DEV]` tasks: API, database, frontend logic, data loading, game rules, physics |
| `designer` | `[DESIGN]` tasks: Penpot, tokens, components, page layouts, 3D visuals |
| `qa` | `[QA]` tasks, full test runs, browser checks, bug reports |
| `code-reviewer` | Reviewing a finished task or feature before merge |

## Who changes which files

The plan may name exact paths. These are the defaults.

| Files | Owner |
|---|---|
| `apps/api/**` except acceptance tests | developer |
| `apps/web/src/lib/**` logic, `+page.ts`, `+page.server.ts`, `+layout*.ts`, `hooks.*.ts` | developer |
| `packages/sim/**` | developer |
| `packages/api-client/**` | generated; developer runs the generator and owns the small handwritten files |
| `packages/ui/**`, `packages/tokens/**`, `packages/engine/**` | designer |
| `.svelte` page and layout files | designer for markup and styles; developer may wire data in the `<script>` block |
| `apps/web/messages/**` | whoever adds the text |
| `tests/e2e/**` and API acceptance tests | QA |
| Unit and integration tests next to the code | the agent that owns that code |

## Commits and branches

- `develop` is the development environment and `main` is production. Both change only through pull requests.
- Create each feature branch from `develop` and open its pull request into `develop`. Never commit to `develop` or `main`.
- A human releases to production by merging a pull request from `develop` into `main`.
- One logical change per commit, after its checks pass. Use Conventional Commits, for example `feat(api): add status endpoint` or `test(e2e): add status page scenarios`.
- Acceptance tests may fail on the feature branch until the feature is done. `develop` and `main` never contain failing acceptance tests.

## Never

- Edit generated API code by hand.
- Add a dependency without a reason in the plan, or use one that needs a paid licence.
- Use real Formula 1 names, logos, teams, drivers or sponsors.
- Store secrets in the repository. Local secrets go in `.env.local`, which is not committed.
- Merge, deploy, or change the constitution.
