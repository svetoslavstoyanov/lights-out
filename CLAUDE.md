# Lights Out

A browser racing game about open-wheel racing. SvelteKit and Three.js in the browser, a .NET 10 API, and PostgreSQL. It is built with Spec Kit and Claude Code as a public example of spec-driven AI development.

## Read first

- `.specify/memory/constitution.md`: the rules for everything
- `docs/roadmap.md`: the order of features
- `docs/decisions/0007-api-structure.md`: how the API is built, before you change it
- `specs/<current feature>/`: the spec, plan and tasks being worked on

This file only adds working instructions. It does not repeat the constitution.

## Which rules win

1. The constitution
2. The current feature's spec, plan and `tasks.md`
3. This file
4. The skills in `.claude/skills`

- Accessibility target: WCAG 2.2 AA, even where a skill says 2.1.
- What to test, and at which level, comes from principle II, even where a skill or persona asks for more.
- Interfaces use shadcn-svelte and the values in `packages/tokens`.
- When a skill points to `references/<file>`, read `.claude/addy/references/<file>`.
- When a skill suggests its own spec or plan document, use the Spec Kit files instead.

## Commands

Whenever a command changes, update this table in the same pull request.

`.claude/settings.json` has a hook that refuses commits on `develop` and `main`, a hook that formats each edited file, a `Stop` hook that runs the fast checks before a session may finish, and a deny rule for the generated API code folder.

The commands must also work in a fresh worktree, because parallel agents use them:
- Install works there without manual steps. Gitignored files a worktree needs are listed in `.worktreeinclude`.
- Two worktrees can run the app and tests at once: ports and database names come from settings, not fixed values.

Put temporary notes, logs, screenshots and exported designs in `.tmp/` of your checkout, not in `/tmp`. Git and the checks ignore it.

| Task | Command |
|---|---|
| Install everything | `node scripts/setup.ts` |
| Start everything | `vp run start` |
| Stop the local services, keep the data | `vp run stop` |
| Run all checks | `vp run verify` |
| One group of checks, as in one pull request job | `vp run verify:web`, `verify:api`, `verify:browser`, `verify:tooling`, `verify:generated` or `verify:secrets` |
| Fast checks, without Docker | `vp run verify:fast` |
| Fix formatting | `vp run format` |
| Unit tests | `vp run test:unit` |
| One unit test file | `vp run test:unit <file>` |
| API tests | `vp run test:api` |
| One API test | `vp run test:api --test <name>` |
| All browser tests, with the slow ones of the commands | `vp run test:e2e` |
| Tests of the app's pages only, about one minute | `vp run test:e2e browser outage` |
| One browser test file | `vp run test:e2e <file>` |
| Generate the API client, token CSS, test language and licence texts | `vp run generate` |
| Database: add, apply, reset changes | `vp run db:add <Name>`, `vp run db:apply`, `vp run db:reset` |
| Empty `.tmp/`, the folder for temporary files | `vp run clean` |
| Update Addy's skills | `bash scripts/install-addy-skills.sh <commit>` |

## How a feature is built

The model and effort of each step are set at the top of `.claude/skills/speckit-*/SKILL.md` and `.claude/agents/*.md`. A Spec Kit update may remove these lines from the skills, so check them with `git diff` afterwards.

1. `/speckit-specify` writes the spec. A human approves it.
   - Keep a feature small: about 30 to 40 tasks. If the spec looks bigger, suggest how to split it before the human approves it.
2. `/speckit-plan` writes the plan.
   - Use `source-driven-development` for every library, version and framework choice, with links in `research.md`.
   - Use `api-and-interface-design` for everything in `contracts/`.
3. `/speckit-tasks` writes `tasks.md`.
   - The structure comes from `.specify/templates/overrides/tasks-template.md`: an owner on every task (`[QA]`, `[DESIGN]` or `[DEV]`), and for each user story design, then automated acceptance tests, then build, then a QA check. Tests are never optional, and each rule is tested once.
   - With more than 40 tasks, stop and suggest how to split the feature. A human decides.
   - Change the task order or format in that template, not here.
4. `/speckit-implement` builds it.
   - Give each task to the agent named by its owner. The main session coordinates and does not write product code itself.
   - Start `developer` with `model: opus` for tasks about security, sessions, passwords or physics. Its own file sets Sonnet for all other tasks.
   - Tasks marked `[P]` do not depend on each other. Run them in parallel, each agent in its own worktree (`isolation: "worktree"`). The agent runs "Install everything" there first.
   - Tasks without `[P]` run one at a time in the main checkout. Read-only work, such as a review or a QA check, may run alongside anything.
   - When a worktree agent finishes, merge its branch into the feature branch in task order, run the fast checks, then remove the worktree and its branch. If a merge conflicts, abort it and run that task again in the main checkout.
   - After each user story, show the human what QA found missing or unclear in the spec, and settle it before the next story starts.
   - When the first user story passes its check, ask the human once for permission to push this feature's branch, open its draft pull request into `develop` and push later work to it. Then push after each story and fix failed checks before the next one.
5. When all tasks are done, ask `qa` for a full test run and a browser check against the Penpot design, then ask `code-reviewer` for a review.
   - Every bug QA finds first becomes a failing automated test written by QA, then a fix task for the owner.
6. Problems become new tasks for the owning agent. Repeat steps 4 and 5 until QA and the reviewer find nothing serious.
7. A human reads the pull request and merges it.

## Rules for every agent

These apply to an agent that was given a task, not to the main session. A task may allow more only by saying that the human agreed to it.

- Do not push, and change nothing on GitHub.
- Do not tick tasks in `tasks.md`. The main session does that after its review.
- Never read or print `.env.local`, with any tool or command.
- Remove only the files, containers, volumes and programs that your own work created. The local services of the main checkout hold the human's development data.
- Do not run `vp run clean`. Other agents may still need their files in `.tmp/`.
- Change files with the Edit tool, and send independent edits together. Use a script only for large mechanical changes, and say in your report what it changed.
- If you changed files, commit them before you report, and name your branch and commits.
- Report what you did not test, and what you are not sure about.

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

- The branch rules are in the constitution. Never commit to `develop` or `main`.
- One logical change per commit, after its checks pass. Use Conventional Commits, for example `feat(api): add status endpoint` or `test(e2e): add status page scenarios`.

## Never

- Edit generated API code by hand.
- Add a dependency without a reason in the plan, or use one that needs a paid licence.
- Use real Formula 1 names, logos, teams, drivers or sponsors.
- Store secrets in the repository. Local secrets go in `.env.local`, which is not committed.
- Merge, deploy, or change the constitution.
