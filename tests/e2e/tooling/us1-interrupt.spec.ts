import { chmodSync, existsSync, mkdtempSync, writeFileSync } from "node:fs";
import { delimiter, join } from "node:path";
import { execFileSync } from "node:child_process";
import { setTimeout as sleep } from "node:timers/promises";
import { expect } from "@playwright/test";
import { reserveStacks } from "../support/app.ts";
import { start } from "../support/commands.ts";
import { test } from "../support/prepared.ts";

// Ctrl+C while the start command still checks the tools. Nothing is missing, so no message may
// say that something is.

test("US1-AS3 Ctrl+C during the checks does not report a missing tool", async ({ prepared }) => {
  test.skip(process.platform === "win32", "the slow tool is a shell script");
  test.setTimeout(10 * 60_000);

  // A `docker` that takes its time to print its version, as a tool can on its first use.
  const folder = mkdtempSync(join(prepared.directory, "slow-docker-"));
  const real = execFileSync("sh", ["-c", "command -v docker"], { encoding: "utf8" }).trim();
  const asked = join(folder, "asked");
  writeFileSync(
    join(folder, "docker"),
    `#!/bin/sh\nif [ "$1" = --version ]; then : > '${asked}'; sleep 20; fi\nexec '${real}' "$@"\n`,
  );
  chmodSync(join(folder, "docker"), 0o755);
  const env = { ...prepared.env, PATH: `${folder}${delimiter}${prepared.env.PATH}` };

  const stacks = await reserveStacks();
  // What `vp run start` runs. Without `vp`, the test sees when the command itself has ended.
  const program = start(prepared.path, "node", ["scripts/start.ts"], { env });
  try {
    await expect.poll(() => existsSync(asked), { timeout: 60_000 }).toBe(true);
    expect(await program.interrupt(30_000), "the start command ended").toBe(true);

    // Its last words may arrive just after it has ended.
    await sleep(1000);
    expect(program.output()).not.toMatch(/is needed|not found|not running/i);
  } finally {
    await program.stop();
    stacks.release();
  }
});
