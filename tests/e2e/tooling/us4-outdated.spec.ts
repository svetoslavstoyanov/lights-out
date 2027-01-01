import { existsSync, readFileSync, rmSync } from "node:fs";
import { join } from "node:path";
import { expect } from "@playwright/test";
import type { TemporaryClone } from "../support/clone.ts";
import { test } from "../support/prepared.ts";
import { andRestore, check, commit, edit, expectFailure, git } from "../support/verify.ts";

// Outdated generated code, always in a temporary clone, never in this checkout. A pull request has
// only what is committed, so every case is committed before the check runs.

const command = "verify:generated";
const description = "apps/api/openapi/v1.json";
const clientTypes = "packages/api-client/src/generated/types.gen.ts";
// Found by its name, wherever the API keeps it.
const statusModel = "apps/api/src/*/StatusReport.cs";
const designValues = "packages/tokens/tokens.json";
const designCss = "packages/tokens/tokens.css";
const englishTexts = "apps/web/messages/en.json";
const testLanguage = "apps/web/messages/en-XA.json";

const read = (clone: TemporaryClone, path: string) => readFileSync(join(clone.path, path), "utf8");
const status = (clone: TemporaryClone) => git(clone, clone.path, "status", "--porcelain");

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
    // So that the tests below, which look for these names, cannot pass on any output.
    for (const path of [designCss, testLanguage, clientTypes]) expect(output).not.toContain(path);
    expect(await status(prepared), "files changed by the check").toBe("");
  });
});

test("US4-AS2 a changed API model without regenerated code fails verify:generated", async ({
  prepared,
}) => {
  const path = (await git(prepared, prepared.path, "ls-files", statusModel)).trim();

  await refuses(prepared, path, (text) => text.replaceAll("CheckedAt", "ReportedAt"));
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

// Several problems in one run, because each run builds the API. Each file must still be named.
test("US4-AS2 outdated design values, an outdated test language and a file never committed fail verify:generated as in a pull request", async ({
  prepared,
}) => {
  await andRestore(prepared, async () => {
    edit(prepared.path, designValues, (text) => text.replace('"#1f3fb4"', '"#1f3fb5"'));
    edit(prepared.path, englishTexts, (text) => text.replace("Refresh status", "Check again"));
    // A pull request has only what was committed, so the file is not there at all.
    rmSync(join(prepared.path, clientTypes));
    await commit(prepared, "new design values and texts, and a generated file left out");

    expectFailure(
      await check(prepared, command),
      command,
      designCss,
      testLanguage,
      clientTypes,
      "vp run generate",
    );

    expect(await status(prepared), "files changed by the check").toBe("");
    expect(existsSync(join(prepared.path, clientTypes)), clientTypes).toBe(false);
  });
});

test("US4-AS2 a generated file that Git does not know fails verify:generated on a developer's computer", async ({
  prepared,
}) => {
  await andRestore(prepared, async () => {
    // Up to date and in the folder, but never added: a pull request would not have it.
    await git(prepared, prepared.path, "rm", "--quiet", "--cached", clientTypes);
    await git(prepared, prepared.path, "commit", "--quiet", "--no-verify", "-m", "test: not added");
    // Uncommitted work of the developer, which the check must leave as it is.
    edit(prepared.path, designCss, (text) => `${text}/* edited by hand */\n`);
    const files = () => [clientTypes, designCss].map((path) => read(prepared, path));
    const before = { files: files(), status: await status(prepared) };

    expectFailure(
      await check(prepared, command),
      command,
      clientTypes,
      designCss,
      "vp run generate",
    );

    expect({ files: files(), status: await status(prepared) }).toEqual(before);
  });
});
