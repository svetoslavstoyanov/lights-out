# Quickstart: Checking Project Setup

Use this guide to prove that the finished feature works. The commands are defined in [contracts/commands.md](./contracts/commands.md) and the settings in [contracts/configuration.md](./contracts/configuration.md).

## Before you start

Install git, Docker, the .NET 10 SDK, Node 26, pnpm 12 and Vite+. Docker must be running.

## 1. Start from a fresh copy (US1, SC-001, SC-002)

```bash
git clone https://github.com/svetoslavstoyanov/lights-out.git
cd lights-out
node scripts/setup.ts
vp run start
```

- The app is running within 15 minutes of cloning.
- After Ctrl+C, a second `vp run start` is ready in under 60 seconds.
- Changing a text on the status page, then a value in the API, shows up without a restart.

## 2. Status page (US2)

Open the printed web address and go to `/status`. Use the container name shown by `docker ps` for this checkout.

| Do this | Expect |
|---|---|
| Open the page | API and database work, and a version is shown |
| Stop the PostgreSQL container and refresh | The database is unavailable, with a clear message; the rest still works |
| Start the container and refresh | Everything works again |
| Stop only the process `LightsOut.Api`, not `dotnet watch`, and refresh | The page loads and says that the service is unavailable |

Then find one request's trace ID in the web log. The same ID is in the API log.

## 3. Data stays, reset clears it (US1)

1. Add a table by hand to the development database.
2. Stop and start the project. The table is still there.
3. Run `vp run db:reset` and confirm. The table is gone and the app starts normally.

## 4. Clear messages (US1)

| Do this | Expect |
|---|---|
| Remove `PRODUCT_NAME` from `.env` and start | The message names `PRODUCT_NAME` |
| Occupy the web port with another program and start | The message names the port, `WEB_PORT` and `.instance.env` |

## 5. All checks (US3, SC-003, SC-004)

`vp run verify` passes on a clean copy. Then open one draft pull request for each problem and see the named job fail. Close them without merging.

| Problem | Job |
|---|---|
| Bad formatting, a lint error, a type error or a failing unit test in the web app | `web` |
| Bad formatting, an analyzer warning or a failing test in the API | `api` |
| A button without a name | `browser` |
| A changed API model without generated code | `generated` |
| A changed database model without a migration | `generated`; `browser` and `tooling` fail too, because the database cannot be updated |
| A made-up key in the format of a real one | `secrets` |

All jobs on a correct pull request finish in under 10 minutes. A pull request with a failed job cannot be merged.

### Result, 2026-12-25 (T054)

Six draft pull requests into `develop`, each with one commit on top of `aa6d907`. The checks started by themselves on all six. All six are closed and their branches deleted.

| Problem | PR | Failed jobs | Merge state |
|---|---|---|---|
| Failing unit test in the web app | #11 | `web`, `tooling (2)`, `tooling (3)` | blocked |
| Failing test in the API | #12 | `api`, `tooling (3)` | blocked |
| Button without a name | #13 | `browser`, `tooling (3)` | blocked |
| Changed API model, old generated code | #14 | `generated`, `tooling (3)` | blocked |
| Database change without a migration | #15 | `generated`, `browser`, `api`, `tooling` (1, 2 and 3) | blocked |
| Made-up key | #16 | `secrets`, `tooling (3)` | blocked |

- `tooling` fails too because some of its tests run the project's commands on a copy of the branch, and expect them to pass.
- `api` also fails for a database change without a migration, because its tests cannot update the database.
- Blocked: GitHub showed `BLOCKED` for all six, with a required check failed. Draft #10, with all checks passed, showed `CLEAN`. Nobody tried to merge.
- The nine checks of the correct pull request #10 took under 7 minutes from start to end.
- Formatting, lint and type errors and an analyzer warning were not tried on GitHub. The tests in `tests/e2e/tooling/us3-problems.spec.ts` cover them.

## 6. API and web app stay in step (US4, SC-005)

1. Rename `checkedAt` in the API's status model.
2. Run `vp run generate`, then `vp run verify:fast`.
3. The type check fails in the status page. Undo the change and run `vp run generate` again.

Opening an unknown address under `/api/v1/` returns the format in [contracts/errors.md](./contracts/errors.md) with the code `not_found`.

## 7. Two copies at once (US5)

1. Leave the first copy running.
2. Run `git worktree add ../lights-out-second -b try/second`, then setup and start in that folder.
3. Both status pages work at different addresses.
4. Run `vp run test:e2e browser outage` in both at the same time. Both pass. These are the tests of the app's pages. The tests of the commands take the whole computer and have time limits, so run them in one copy at a time.
5. Reset the second copy's database. The first one is unchanged.

## 8. Claude Code (US5)

In a new session, ask how to run the tests and which rules apply to the API client. The answers match `CLAUDE.md`. Ask for an edit in `packages/api-client/src/generated/`. It is refused.

Result, 2026-12-25: a person asked both in a new session, and both answers were as expected.

## 9. Shared look, language and accessibility (US6, SC-006)

- Change the main colour in `packages/tokens/tokens.json` and run `vp run generate`. Every component using it changes.
- Headings use Exo 2 and body text uses Sofia Sans, and the browser loads both from the app, not from Google.
- The page is readable in light and dark mode, and can be used with only a keyboard.
- With `ENABLE_TEST_LANGUAGE=true` and the cookie `PARAGLIDE_LOCALE=en-XA`, every text has accents. With `false`, the page stays in English.
- `vp run test:e2e browser outage` reports no WCAG 2.2 AA problems.
