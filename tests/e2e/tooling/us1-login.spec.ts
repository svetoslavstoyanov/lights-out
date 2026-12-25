import { join } from "node:path";
import { expect } from "@playwright/test";
import { reserveStacks, startApp, stopServices, type Stacks } from "../support/app.ts";
import { execute, start } from "../support/commands.ts";
import { hasTable, makeTable } from "../support/database.ts";
import { changeSetting, removeProject } from "../support/instance.ts";
import { test } from "../support/prepared.ts";

// The login in .env is changed after the database was made with the old one.

const nothing = () => {};

// Any test that needs the app. It needs no page of its own, so only the test mode can fail it.
const browserTests = ["run", "test:e2e", "browser/example.spec.ts"];

// contracts/commands.md: browser tests start with a new, empty database each time.
test("US1-AS4 a table made in the browser tests' database is gone at their next start", async ({
  prepared,
}) => {
  test.setTimeout(15 * 60_000);
  const stacks = await reserveStacks();
  try {
    removeProject(prepared.path, "test");
    const first = await startApp(stacks, prepared.path, "test");
    try {
      makeTable(prepared.path, "qa_old_run", "test");
    } finally {
      await first.stop();
    }

    const second = await startApp(stacks, prepared.path, "test");
    try {
      expect(hasTable(prepared.path, "qa_old_run", "test"), "the table of the last run").toBe(
        false,
      );
    } finally {
      await second.stop();
    }
  } finally {
    removeProject(prepared.path, "test");
    stacks.release();
  }
});

test("US1-AS4 the browser tests still start after the login in .env has changed", async ({
  prepared,
}) => {
  test.setTimeout(20 * 60_000);
  const stacks = await reserveStacks();
  let restore = nothing;
  const run = () => execute(prepared.path, "vp", browserTests, { env: prepared.env, minutes: 8 });
  try {
    removeProject(prepared.path, "test");
    const before = await run();
    expect(before.code, before.output.slice(-3000)).toBe(0);

    restore = changeSetting(join(prepared.path, ".env"), "POSTGRES_PASSWORD", "changed-password");
    const after = await run();
    expect(after.code, after.output.slice(-3000)).toBe(0);
  } finally {
    restore();
    removeProject(prepared.path, "test");
    stacks.release();
  }
});

// contracts/configuration.md: no setting's value is printed, also with characters that Compose
// treats specially. Each part between the `$` is made up and unlike anything else that is printed.
test("US1-AS3 no command prints a part of a POSTGRES_PASSWORD with a $ in it", async ({
  prepared,
}) => {
  test.setTimeout(25 * 60_000);
  const parts = ["qaFirst7f3a", "qaSecond8b4c", "qaThird9d5e"];
  const stacks = await reserveStacks();
  let restore = nothing;

  /** Every command still works, and prints nothing of the password. */
  const check = (command: string, code: number | null, output: string) => {
    expect.soft(code, `"${command}" failed:\n${output.slice(-3000)}`).toBe(0);
    const leaking = output.split("\n").filter((line) => parts.some((part) => line.includes(part)));
    expect.soft(leaking, `lines of "${command}" with a part of the password`).toEqual([]);
  };
  const runAndCheck = async (program: string, args: string[]) => {
    const { code, output } = await execute(prepared.path, program, args, {
      env: prepared.env,
      minutes: 8,
    });
    check(`${program} ${args.join(" ")}`, code, output);
  };

  try {
    // New databases, so that they are made with this password.
    removeProject(prepared.path, "development");
    removeProject(prepared.path, "test");
    restore = changeSetting(join(prepared.path, ".env"), "POSTGRES_PASSWORD", parts.join("$"));

    await runAndCheck("node", ["scripts/setup.ts"]);
    await runAndCheck("vp", ["run", "db:apply"]);

    const app = await startApp(stacks, prepared.path);
    await app.stop();
    check("vp run start", 0, app.program.output());

    await runAndCheck("vp", ["run", "stop"]);
    await runAndCheck("vp", ["run", "db:reset", "--yes"]);
    await runAndCheck("vp", ["run", "stop"]);
    await runAndCheck("vp", browserTests);
  } finally {
    restore();
    removeProject(prepared.path, "development");
    removeProject(prepared.path, "test");
    stacks.release();
  }
});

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
