import { join } from "node:path";
import { expect } from "@playwright/test";
import { reserveStacks, startApp, stopServices, type Stacks } from "../support/app.ts";
import { execute, start } from "../support/commands.ts";
import { hasTable, makeTable } from "../support/database.ts";
import { changeSetting, removeProject } from "../support/instance.ts";
import { test } from "../support/prepared.ts";

// The login in .env is changed after the database was made with the old one.

const nothing = () => {};

/** Makes the database with the current login, then runs `use` with one setting changed. */
async function withChangedLogin(
  clone: string,
  name: string,
  value: string,
  use: () => Promise<void>,
  before = nothing,
): Promise<void> {
  const stacks: Stacks = await reserveStacks();
  let restore = nothing;
  try {
    const app = await startApp(stacks, clone);
    try {
      before();
    } finally {
      await app.stop();
    }
    restore = changeSetting(join(clone, ".env"), name, value);
    await use();
  } finally {
    restore();
    await stopServices(clone);
    stacks.release();
  }
}

for (const [name, value] of [
  ["POSTGRES_PASSWORD", "password-qa-hidden-7f3a"],
  ["POSTGRES_USER", "user_qa_hidden_7f3a"],
]) {
  test(`US1-AS3 a ${name} that the database does not accept is named, not printed`, async ({
    prepared,
  }) => {
    test.setTimeout(15 * 60_000);
    await withChangedLogin(prepared.path, name, value, async () => {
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
        expect.soft(output, "the setting's name").toMatch(new RegExp(`\\b${name}\\b`));
        expect.soft(output, "the file to change").toMatch(/(?<![\w.])\.env(?!\w|\.\w)/);
        expect.soft(output, "the setting's value").not.toMatch(/qa.hidden.7f3a/);
      } finally {
        await program.stop();
      }
    });
  });
}

test("US1-AS4 db:reset after a changed password works, or deletes nothing", async ({
  prepared,
}) => {
  test.setTimeout(15 * 60_000);
  let code: number | null = null;
  let output = "";
  try {
    await withChangedLogin(
      prepared.path,
      "POSTGRES_PASSWORD",
      "another-local-password",
      async () => {
        ({ code, output } = await execute(prepared.path, "vp", ["run", "db:reset", "--yes"], {
          env: prepared.env,
          minutes: 3,
        }));
        // A reset that succeeds has removed the table. One that fails must not have removed it.
        if (code !== 0) {
          const kept = () => hasTable(prepared.path, "qa_login");
          expect(kept, `the database is gone, although it failed:\n${output}`).not.toThrow();
          expect(kept(), output).toBe(true);
        }
      },
      () => makeTable(prepared.path, "qa_login"),
    );
  } finally {
    // The reset made a database with the changed password, and .env has the first one again.
    // The next test gets a new database, also when this one failed midway.
    removeProject(prepared.path, "development");
  }
});
