# Contract: Commands

All commands run from the repository root. They end with an exit code other than 0 when something fails. `README.md` and `CLAUDE.md` have the same commands.

| Task | Command |
|---|---|
| Install everything | `node scripts/setup.ts` |
| Start everything | `vp run start` |
| Stop the local services, keep the data | `vp run stop` |
| Run all checks | `vp run verify` |
| Fast checks | `vp run verify:fast` |
| One group of checks, as in one pull request job | `vp run verify:web`, `verify:api`, `verify:browser`, `verify:tooling`, `verify:generated` or `verify:secrets` |
| Fix formatting | `vp run format` |
| Unit tests | `vp run test:unit` |
| One unit test file | `vp run test:unit <file>` |
| API tests | `vp run test:api` |
| One API test | `vp run test:api --test <name>` |
| All browser tests, with the slow ones of the commands | `vp run test:e2e` |
| Tests of the app's pages only, about one minute | `vp run test:e2e browser outage` |
| One browser test file | `vp run test:e2e <file>` |
| Generate the API client, token CSS, test language and licence texts | `vp run generate` |
| Database: add a change | `vp run db:add <Name>` |
| Database: apply changes | `vp run db:apply` |
| Database: reset | `vp run db:reset` |
| Empty `.tmp/`, the folder for temporary files | `vp run clean` |

## Behaviour

- **Install** needs only git, Node, pnpm, Vite+, the .NET 10 SDK and Docker. It installs packages, .NET tools and the test browser, and creates missing settings files. Running it again is safe.
- **Start** applies database changes, prints the addresses and keeps running. Ctrl+C stops the web app and API. The containers and their data stay.
- **All checks** runs every check from the pull request except `release-source`, which exists only there. Independent parts run at the same time. It shows every failure, not only the first.
- **`verify:browser`** tests the pages, and **`verify:tooling`** the commands. `verify:tooling` passes `--shard=1/3` on, so that several runners can share the work. It runs the tests tagged `@alone` last, one at a time.
- **`verify:secrets`** searches the whole history of the branch, because a secret that was committed and removed again is still public. It never prints the secret itself. It keeps all the default rules, with one exception for a common password that the browser tests type, which `.gitleaks.toml` explains and this command also tests.
- **Fast checks** covers formatting, linting, colours in components, types, unit tests and the API tests that need no Docker. The `Stop` hook uses it.
- **Generate** updates the OpenAPI file, API client, design token CSS, test language and licence texts of the code that players receive. The same input always gives the same files.
- **Reset** deletes only this checkout's development database. It names the database and asks first. Only `y` or `yes` confirms, and the answer may be piped. `--yes` skips the question. It also works while the project runs.
- **Clean** deletes everything in this checkout's `.tmp/`, which Git and the checks ignore, and nothing else. It takes no arguments. It refuses when `.tmp` is a link, and removes links inside it without following them. The tests' copies of the project and the lock files stay in the system's temporary folder: a copy inside the repository could find the packages and settings of the folders above it, and all checkouts share the locks.
- **Browser tests** start with a new, empty database each time, in storage of their own.
- No command stops or changes another checkout.
