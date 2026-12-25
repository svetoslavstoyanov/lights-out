import { existsSync, readdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { expect } from "@playwright/test";
import { execute, run } from "../support/commands.ts";
import { test } from "../support/prepared.ts";

// A field of the status report is renamed in a temporary clone, never in this checkout.

const openapiFile = "apps/api/openapi/v1.json";
const generatedFolder = "packages/api-client/src/generated";
const apiSources = "apps/api/src";

/** Every file below a folder, without build output. */
function filesIn(folder: string): string[] {
  if (!existsSync(folder)) return [];
  return readdirSync(folder, { withFileTypes: true }).flatMap((entry) => {
    const path = join(folder, entry.name);
    if (!entry.isDirectory()) return [path];
    return ["bin", "obj"].includes(entry.name) ? [] : filesIn(path);
  });
}

const read = (files: string[]) => new Map(files.map((file) => [file, readFileSync(file, "utf8")]));

/** The generated files of the API client. */
const generated = (clone: string) => read(filesIn(join(clone, generatedFolder)));

const filesWith = (files: Map<string, string>, pattern: RegExp) =>
  [...files].filter(([, content]) => pattern.test(content)).map(([file]) => file);

/** `checkedAt` becomes `reportedAt` in the API's model. */
function renameField(clone: string): void {
  let renamed = 0;
  for (const file of filesIn(join(clone, apiSources))) {
    if (!file.endsWith(".cs")) continue;
    const before = readFileSync(file, "utf8");
    const after = before.replace(/\b([Cc])heckedAt\b/g, (_, first) => {
      renamed++;
      return first === "C" ? "ReportedAt" : "reportedAt";
    });
    if (after !== before) writeFileSync(file, after);
  }
  expect(renamed, `"CheckedAt" in the C# files of ${apiSources}`).toBeGreaterThan(0);
}

test("US4-AS1 SC-005 a renamed API field changes the generated code and fails the type check", async ({
  prepared,
}) => {
  test.setTimeout(15 * 60_000);
  const clone = prepared.path;
  const options = { env: prepared.env, minutes: 5 };
  const git = (...args: string[]) => run(clone, "git", args, options);
  const generate = () => run(clone, "vp", ["run", "generate"], options);
  const checkTypes = () => execute(join(clone, "apps/web"), "vp", ["run", "check"], options);
  const start = (await git("rev-parse", "HEAD")).trim();

  try {
    await generate();
    await git("add", "--all");
    await git("commit", "--quiet", "--allow-empty", "--no-verify", "--message", "test: generated");
    await generate();
    expect(await git("status", "--porcelain"), "files changed by a second run").toBe("");

    const openapi = join(clone, openapiFile);
    expect(readFileSync(openapi, "utf8"), openapiFile).toContain("checkedAt");
    expect(filesWith(generated(clone), /\bcheckedAt\b/).length).toBeGreaterThan(0);
    const before = await checkTypes();
    expect(before.code, `the type check before the change:\n${before.output.slice(-3000)}`).toBe(0);

    renameField(clone);
    await generate();

    expect(readFileSync(openapi, "utf8"), openapiFile).toContain("reportedAt");
    const files = generated(clone);
    expect(filesWith(files, /\bcheckedAt\b/), "generated files with the old name").toEqual([]);
    // The types, and the Zod rules that check an answer.
    expect(
      filesWith(files, /\breportedAt\??:\s*(?!z\.)[A-Za-z]/).length,
      "generated types with the new field",
    ).toBeGreaterThan(0);
    expect(
      filesWith(files, /\breportedAt:\s*z\./).length,
      "generated Zod rules with the new field",
    ).toBeGreaterThan(0);
    // The function of the endpoint is generated too. A field's name does not appear in it.
    expect(
      filesWith(files, /export (?:const|function) getStatus\b/).length,
      "the generated function of getStatus",
    ).toBeGreaterThan(0);

    const after = await checkTypes();
    expect(after.code, "exit code of the type check after the rename").not.toBe(0);
    expect(after.output, "the field that the web app still uses").toContain("checkedAt");
  } finally {
    // The clone is shared, so it gets its first files back.
    await git("reset", "--quiet", "--hard", start);
    await git("clean", "--quiet", "--force", "-d");
  }
});
