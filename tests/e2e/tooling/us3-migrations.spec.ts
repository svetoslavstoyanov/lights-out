import { readFileSync } from "node:fs";
import { join } from "node:path";
import { expect } from "@playwright/test";
import type { TemporaryClone } from "../support/clone.ts";
import { execute, run } from "../support/commands.ts";
import { test } from "../support/prepared.ts";
import {
  addTable,
  andRestore,
  check,
  commit,
  dbContext,
  expectFailure,
  git,
  modelSnapshot,
  pendingModelChanges,
  write,
} from "../support/verify.ts";

// spec.md, edge case: two pull requests change the database structure, and a check shows the
// conflict before merge. Two branches of a temporary clone stand for the two pull requests.

/** A branch that adds a table and its migration, made with the documented command. */
async function branchWithTable(
  clone: TemporaryClone,
  from: string,
  branch: string,
  table: string,
): Promise<void> {
  await git(clone, clone.path, "checkout", "--quiet", "-b", branch, from);
  addTable(clone.path, table);
  await run(clone.path, "vp", ["run", "db:add", `Add${table}`], { env: clone.env, minutes: 5 });
  await commit(clone, `add ${table}`);
}

/** Runs `use` on the first of two branches that each add a table, then removes both. */
async function withTwoBranches(clone: TemporaryClone, use: () => Promise<void>): Promise<void> {
  await andRestore(clone, async () => {
    const start = (await git(clone, clone.path, "rev-parse", "HEAD")).trim();
    await branchWithTable(clone, start, "us3-first", "Us3Team");
    await branchWithTable(clone, start, "us3-second", "Us3Driver");
    await git(clone, clone.path, "checkout", "--quiet", "us3-first");
    await use();
  });
  await git(clone, clone.path, "branch", "--quiet", "--delete", "--force", "us3-first");
  await git(clone, clone.path, "branch", "--quiet", "--delete", "--force", "us3-second");
}

const merge = (clone: TemporaryClone) =>
  execute(clone.path, "git", ["merge", "--no-edit", "us3-second"], { env: clone.env });

const conflicts = async (clone: TemporaryClone) =>
  (await git(clone, clone.path, "diff", "--name-only", "--diff-filter=U")).split("\n");

test.beforeEach(() => test.setTimeout(20 * 60_000));

test("US3 two branches that change the model end in a git conflict or a failed check", async ({
  prepared,
}) => {
  await withTwoBranches(prepared, async () => {
    const { code, output } = await merge(prepared);

    if (code === 0) {
      expectFailure(
        await check(prepared, "verify:generated"),
        "verify:generated",
        pendingModelChanges,
      );
    } else {
      // The snapshot, so that the conflict does not depend on where the model's source changed.
      expect(await conflicts(prepared), output).toContain(modelSnapshot);
    }
  });
});

test("US3 a model conflict that was resolved by keeping one side fails verify:generated", async ({
  prepared,
}) => {
  await withTwoBranches(prepared, async () => {
    const source = () => readFileSync(join(prepared.path, dbContext), "utf8");
    const second = await git(prepared, prepared.path, "show", `us3-second:${dbContext}`);
    const secondTable = second.split("\n").find((line) => line.includes("Us3Driver"))!;
    const first = source();

    const { code, output } = await merge(prepared);
    expect(code, `the merge must conflict for this test:\n${output}`).not.toBe(0);
    // Both tables stay in the model, but the snapshot knows only the first.
    write(prepared.path, dbContext, first.replace(/\}\s*$/, `${secondTable}\n}\n`));
    await git(prepared, prepared.path, "checkout", "--ours", "--", modelSnapshot);
    await commit(prepared, "resolve the merge wrongly");

    expectFailure(
      await check(prepared, "verify:generated"),
      "verify:generated",
      pendingModelChanges,
    );
  });
});
