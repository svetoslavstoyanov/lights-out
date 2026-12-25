import { readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { expect } from "@playwright/test";
import { reserveStacks, startApp, stopServices, type App } from "../support/app.ts";
import { execute } from "../support/commands.ts";
import { test } from "../support/prepared.ts";

// The other documented commands are used while the project runs. The running project keeps
// working, and a change still appears without restarting it.

/** The status and the heading, or the name of SvelteKit's error. */
const page = (app: App) =>
  fetch(`${app.url}/`, { signal: AbortSignal.timeout(10_000) })
    .then(async (response) => {
      const shown = (await response.text()).match(/<h1[^>]*>[^<]*<\/h1>|env_invalid/);
      return `${response.status} ${shown?.[0] ?? "no heading"}`;
    })
    .catch((error) => String(error));

/** Runs a command next to the running app, then changes a text and waits to see it. */
async function expectStillWorking(
  clone: string,
  env: NodeJS.ProcessEnv,
  stacks: number,
  args: string[],
): Promise<void> {
  const messages = join(clone, "apps/web/messages/en.json");
  const original = readFileSync(messages, "utf8");
  const reserved = await reserveStacks(stacks);
  try {
    const app = await startApp(reserved, clone);
    try {
      expect(await page(app)).toMatch(/^200 /);

      const { code, output } = await execute(clone, "vp", args, { env, minutes: 10 });
      expect(code, output.slice(-3000)).toBe(0);

      writeFileSync(messages, original.replace("Welcome to", "Changed while running, welcome to"));
      await expect
        .poll(() => page(app), {
          message: `the page after "vp ${args.join(" ")}"`,
          timeout: 30_000,
        })
        .toMatch(/^200 .*Changed while running/);
    } finally {
      writeFileSync(messages, original);
      await app.stop();
    }
    await stopServices(clone);
  } finally {
    reserved.release();
  }
}

test("US1-AS2 the running project keeps working while the unit tests run", async ({ prepared }) => {
  test.setTimeout(15 * 60_000);
  await expectStillWorking(prepared.path, prepared.env, 1, ["run", "test:unit"]);
});

test("US1-AS2 the running project keeps working while the browser tests make a production build", async ({
  prepared,
}) => {
  test.setTimeout(20 * 60_000);
  // The browser tests run their own copy of the app, so this takes two stacks.
  await expectStillWorking(prepared.path, prepared.env, 2, [
    "run",
    "test:e2e",
    "browser/example.spec.ts",
  ]);
});
