import { expect } from "@playwright/test";
import { withApp } from "../support/app.ts";
import { execute } from "../support/commands.ts";
import { hasTable, makeTable, rows } from "../support/database.ts";
import { containers, instanceName, instanceSetting } from "../support/instance.ts";
import { test } from "../support/prepared.ts";

// Each test makes its own table, so the order does not matter.

test("US1-AS4 a hand-made table survives stopping and starting the project", async ({
  prepared,
}) => {
  test.setTimeout(15 * 60_000);
  await withApp(prepared.path, async () => makeTable(prepared.path, "qa_survives"));
  expect(containers(instanceName(prepared.path)), "services of the stopped project").toEqual([]);

  await withApp(prepared.path, async () => {
    expect(rows(prepared.path, "qa_survives")).toBe("by hand");
  });
});

test("US1-AS4 a refused reset question names the database and changes nothing", async ({
  prepared,
}) => {
  test.setTimeout(15 * 60_000);
  await withApp(prepared.path, async (app) => {
    makeTable(prepared.path, "qa_refused");

    const { code, output } = await execute(prepared.path, "vp", ["run", "db:reset"], {
      env: prepared.env,
      input: "n\n",
      minutes: 2,
    });

    expect(code, `the command ended:\n${output}`).not.toBeNull();
    expect(output, "the question names the database").toContain(
      instanceSetting(prepared.path, "POSTGRES_DB"),
    );
    expect(rows(prepared.path, "qa_refused")).toBe("by hand");
    expect((await fetch(`${app.url}/`)).ok).toBe(true);
  });
});

test("US1-AS4 db:reset --yes removes the content and the project starts normally", async ({
  prepared,
}) => {
  test.setTimeout(15 * 60_000);
  await withApp(prepared.path, async () => {
    makeTable(prepared.path, "qa_removed");

    const { code, output } = await execute(prepared.path, "vp", ["run", "db:reset", "--yes"], {
      env: prepared.env,
      minutes: 3,
    });

    expect(code, output).toBe(0);
    expect(hasTable(prepared.path, "qa_removed")).toBe(false);
  });

  await withApp(prepared.path, async () => {
    expect(hasTable(prepared.path, "qa_removed")).toBe(false);
  });
});
