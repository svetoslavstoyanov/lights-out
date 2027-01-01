# Pull Request Checks

| Job | Change |
|---|---|
| `web`, `api`, `generated`, `secrets`, `release-source` | As before |
| `browser (1)`, `browser (2)` | The browser tests in two parts |
| `tooling (1)` to `tooling (3)` | Always report. Their steps run only if a covered file changed, or the pull request goes into `main` |

Covered files: `scripts/**`, `.github/**`, `tests/e2e/tooling/**`, `tests/e2e/support/**`, `package.json`, `pnpm-*.yaml`, `vite.config.*`, `apps/api/global.json`, the Compose file, `.env.example`, `.gitleaks.toml`, `tests/e2e/playwright.config.ts`, `tests/e2e/package.json`, `tsconfig.json`, `eslint.config.js`, `.node-version`, `.worktreeinclude`, `.mcp.json`, `.claude/**`, `.specify/templates/**`, `CLAUDE.md`.

Not covered on purpose: `specs/**` and `docs/**`. A few tooling tests read them, but every feature changes them, so the slow tests would run on every pull request.

A file counts as changed if it differs between the base and the merge commit of the pull request.

The steps are skipped, not the job: a skipped matrix job reports no `tooling (1)`, and a pull request would wait for it forever.

Locally, `vp run verify` still runs everything.

Accepted risk: a product change can break a tooling test, which then shows only on a pull request into `main` or in a full run.
