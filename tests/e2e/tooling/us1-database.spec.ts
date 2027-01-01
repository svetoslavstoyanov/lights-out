import { expect } from "@playwright/test";
import { withApp } from "../support/app.ts";
import { execute, run } from "../support/commands.ts";
import { hasTable, makeTable, rows } from "../support/database.ts";
import { instanceSetting } from "../support/instance.ts";
import { test } from "../support/prepared.ts";

test("US1-AS4 data stays over a stop, db:apply and a refused reset, and db:reset --yes removes it", async ({
  prepared,
}) => {
  test.setTimeout(20 * 60_000);
  const options = { env: prepared.env, minutes: 5 };
  await withApp(prepared.path, async () => makeTable(prepared.path, "qa_data"));

  await run(prepared.path, "vp", ["run", "db:apply"], options);

  await withApp(prepared.path, async () => {
    expect(rows(prepared.path, "qa_data"), "after `vp run stop`").toBe("by hand");

    const refused = await execute(prepared.path, "vp", ["run", "db:reset"], {
      ...options,
      input: "n\n",
    });

    expect(refused.code, `the command ended:\n${refused.output}`).not.toBeNull();
    expect(refused.output, "the question names the database").toContain(
      instanceSetting(prepared.path, "POSTGRES_DB"),
    );
    expect(rows(prepared.path, "qa_data"), "after a refused reset").toBe("by hand");

    await run(prepared.path, "vp", ["run", "db:reset", "--yes"], options);

    expect(hasTable(prepared.path, "qa_data")).toBe(false);
  });
});
