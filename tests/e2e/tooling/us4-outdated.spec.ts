import { expect } from "@playwright/test";
import type { TemporaryClone } from "../support/clone.ts";
import { test } from "../support/prepared.ts";
import { andRestore, check, commit, edit, expectFailure } from "../support/verify.ts";

// Outdated generated code, always in a temporary clone, never in this checkout. A pull request has
// only what is committed, so every case is committed before the check runs.

const command = "verify:generated";
const description = "apps/api/openapi/v1.json";
const clientTypes = "packages/api-client/src/generated/types.gen.ts";
const statusModel = "apps/api/src/LightsOut.Api/Status/StatusReport.cs";

/** Changes one file, commits it, and expects the check to fail and name the command to run. */
async function refuses(
  clone: TemporaryClone,
  path: string,
  change: (text: string) => string,
): Promise<void> {
  await andRestore(clone, async () => {
    edit(clone.path, path, change);
    await commit(clone, "outdated generated code");

    expectFailure(await check(clone, command), command, "vp run generate");
  });
}

test.beforeEach(() => test.setTimeout(20 * 60_000));

test("US4-AS2 up-to-date generated code passes verify:generated", async ({ prepared }) => {
  await andRestore(prepared, async () => {
    const { code, output } = await check(prepared, command);

    expect(code, `"vp run ${command}" printed at the end:\n${output.slice(-4000)}`).toBe(0);
  });
});

test("US4-AS2 a changed API model without regenerated code fails verify:generated", async ({
  prepared,
}) => {
  await refuses(prepared, statusModel, (text) => text.replaceAll("CheckedAt", "ReportedAt"));
});

// Each half alone, so that neither is left out of the comparison.

test("US4-AS2 an outdated API description fails verify:generated", async ({ prepared }) => {
  await refuses(prepared, description, (text) =>
    text.replace("Report whether the API and database work", "An older summary"),
  );
});

test("US4-AS2 an outdated generated API client fails verify:generated", async ({ prepared }) => {
  await refuses(prepared, clientTypes, (text) => text.replaceAll("checkedAt", "checkedOn"));
});
