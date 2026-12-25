# 0001: Each checkout has its own ports and names

**Date**: 2026-12-24 | **Status**: Accepted

## Context

Several copies of this project often run on one computer. Agents work at the same time, each in its own git worktree, and a developer may have the app open as well. With fixed ports, only one copy could start. With one database name, a test in one copy could change the data of another.

## Decision

- `node scripts/setup.ts` writes the file `.instance.env` once in each checkout. It holds the ports, the database name and `INSTANCE_NAME`.
- The main checkout gets fixed ports that are easy to remember, such as 5173 for the web app. If one is in use during setup, it gets a block of ports like a worktree.
- A worktree gets a block of ten ports between 20000 and 29999. The block is chosen from the path of the worktree. If another worktree or program uses it, setup takes another one.
- Names always come from the path. `INSTANCE_NAME` is the name of the Docker Compose project, so containers, networks and data are separate too.

All rules are in [configuration.md](../../specs/001-project-setup/contracts/configuration.md).

## Reasons

- **A separate file.** `.worktreeinclude` copies `.env` and `.env.*` into each new worktree, so ports in those files would be the same everywhere. SvelteKit also [reads `.env` and `.env.local` by itself](https://svelte.dev/docs/kit/environment-variables). The name `.instance.env` avoids both.
- **Ports below 30000.** Linux, macOS and Windows normally take the ports that they give to programs from a higher range, so clashes are rare.
- **Not random ports on each start.** The addresses would change all the time.
- **Not ports chosen by hand.** A new worktree must work without manual steps.

## Consequences

- Copies can run the app and the tests at the same time.
- Scripts, tests and documents must never use a fixed port or database name. They read the settings.
- The address of the app differs in each worktree. `.instance.env` shows its ports, and each port may be changed there.
- A checkout that is moved keeps its file, and with it the old name. A checkout whose file is deleted gets a new one from setup.
- A folder copied after setup has the same file and so shares the containers and data of the original. Delete `.instance.env` in the copy, then run setup.
- Containers and data stay in Docker after a worktree is deleted, until someone removes them.
