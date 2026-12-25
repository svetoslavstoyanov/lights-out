import { test as base } from "@playwright/test";
import { makeTemporaryClone, type TemporaryClone } from "./clone.ts";
import { endPrograms, run } from "./commands.ts";
import { removeServices } from "./instance.ts";

/** Runs the install command in a clone or worktree. */
export async function install(path: string, env: NodeJS.ProcessEnv): Promise<void> {
  await run(path, "node", ["scripts/setup.ts"], { env, minutes: 15 });
}

/** Removes the clone, with the containers and data of it and of the worktrees named. */
export function discard(clone: TemporaryClone, worktrees: string[] = []): void {
  try {
    // A test that was interrupted may still have programs there, which could start services again.
    endPrograms(clone.directory);
    for (const path of [clone.path, ...worktrees]) removeServices(path);
  } finally {
    clone.remove();
  }
}

/**
 * `prepared` is an installed clone that the tests of one worker share. A test that uses it puts
 * back every file it changes and leaves nothing running. Its data may hold other tests' tables.
 * After a failed test, Playwright starts a new worker, which gets a new clone.
 */
export const test = base.extend<object, { prepared: TemporaryClone }>({
  prepared: [
    // eslint-disable-next-line no-empty-pattern
    async ({}, use) => {
      const clone = makeTemporaryClone();
      try {
        await install(clone.path, clone.env);
        await use(clone);
      } finally {
        discard(clone);
      }
    },
    { scope: "worker", timeout: 20 * 60_000 },
  ],
});
