import { join } from "node:path";
import { expect } from "@playwright/test";
import { reserveStacks, startApp, stopServices } from "../support/app.ts";
import { start } from "../support/commands.ts";
import { changeSetting, removeProject } from "../support/instance.ts";
import { test } from "../support/prepared.ts";

// The password in .env is changed after the database was made with the old one, so the database's
// own library gets to report it. No command may print a setting's value.

test("US1-AS3 a POSTGRES_PASSWORD that the database does not accept is named, not printed", async ({
  prepared,
}) => {
  test.setTimeout(15 * 60_000);
  const stacks = await reserveStacks();
  let restore: (() => void) | undefined;
  try {
    // Makes the database with the first password.
    await (await startApp(stacks, prepared.path)).stop();
    restore = changeSetting(
      join(prepared.path, ".env"),
      "POSTGRES_PASSWORD",
      "password-qa-hidden-7f3a",
    );

    const program = start(prepared.path, "vp", ["run", "start"], { env: prepared.env });
    try {
      await expect
        .poll(() => !program.running() || program.output().includes("Everything is running"), {
          timeout: 3 * 60_000,
        })
        .toBe(true);
      const output = program.output();

      expect(output, "the start command went on").not.toContain("Everything is running");
      expect(await program.ended, output).not.toBe(0);
      expect.soft(output, "the setting's name").toMatch(/\bPOSTGRES_PASSWORD\b/);
      expect.soft(output, "the file to change").toMatch(/(?<![\w.])\.env(?!\w|\.\w)/);
      // Not through `toContain`, which would print the whole output again.
      expect.soft(output.includes("qa-hidden-7f3a"), "the password was printed").toBe(false);
    } finally {
      await program.stop();
    }
  } finally {
    restore?.();
    await stopServices(prepared.path);
    // The next test of this worker gets a database with the clone's own password.
    removeProject(prepared.path, "development");
    stacks.release();
  }
});
