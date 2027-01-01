import { expect } from "@playwright/test";
import { test } from "../support/prepared.ts";
import { andRestore, check, commit, edit, expectFailure, git } from "../support/verify.ts";

// Outdated generated code, in a temporary clone, never in this checkout. A pull request has only
// what is committed, so the change is committed before the check runs. The unit tests in
// scripts/outdated.test.ts have the other ways to be outdated.

test("US4-AS2 a changed API model without regenerated code fails verify:generated", async ({
  prepared,
}) => {
  test.setTimeout(20 * 60_000);
  // Found by its name, wherever the API keeps it.
  const pattern = "apps/api/src/*/StatusReport.cs";
  const model = (await git(prepared, prepared.path, "ls-files", pattern)).trim();
  expect(model, pattern).toBeTruthy();

  await andRestore(prepared, async () => {
    edit(prepared.path, model, (text) => text.replaceAll("CheckedAt", "ReportedAt"));
    await commit(prepared, "outdated generated code");

    expectFailure(await check(prepared, "verify:generated"), "verify:generated", "vp run generate");
  });
});
