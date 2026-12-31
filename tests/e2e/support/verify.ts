// Runs the check commands (contracts/commands.md) in a temporary clone that has a problem.
import { existsSync, mkdirSync, readdirSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { expect } from "@playwright/test";
import { reserveStacks } from "./app.ts";
import type { TemporaryClone } from "./clone.ts";
import { execute, run, type Result } from "./commands.ts";

export function write(folder: string, path: string, text: string): void {
  mkdirSync(dirname(join(folder, path)), { recursive: true });
  writeFileSync(join(folder, path), text);
}

export function edit(folder: string, path: string, change: (text: string) => string): void {
  const before = readFileSync(join(folder, path), "utf8");
  const after = change(before);
  expect(after, `the change to ${path}`).not.toBe(before);
  writeFileSync(join(folder, path), after);
}

export const git = (clone: TemporaryClone, folder: string, ...args: string[]) =>
  run(folder, "git", args, { env: clone.env });

/** Commits everything, because a pull request only has what is committed. */
export async function commit(
  clone: TemporaryClone,
  message: string,
  folder = clone.path,
): Promise<void> {
  await git(clone, folder, "add", "--all");
  await git(clone, folder, "commit", "--quiet", "--no-verify", "--message", `test: ${message}`);
}

/** Runs `use`, then gives the shared clone back as it was and checks that it is clean. */
export async function andRestore(clone: TemporaryClone, use: () => Promise<void>): Promise<void> {
  const head = async () => (await git(clone, clone.path, "rev-parse", "HEAD")).trim();
  const start = await head();
  const branch = (await git(clone, clone.path, "branch", "--show-current")).trim();
  try {
    await use();
  } finally {
    await git(clone, clone.path, "reset", "--quiet", "--hard");
    await git(clone, clone.path, "clean", "--quiet", "--force", "-d");
    // Without a branch, as in the pull request jobs of GitHub, back to the commit itself.
    await git(clone, clone.path, "checkout", "--quiet", branch || start);
    await git(clone, clone.path, "reset", "--quiet", "--hard", start);
  }
  expect(await head(), "the commit of the clone afterwards").toBe(start);
  expect(await git(clone, clone.path, "status", "--porcelain"), "the clone afterwards").toBe("");
}

/** The environment of the check commands in a clone (see "nested" in playwright.config.ts). */
export const checkEnv = (clone: TemporaryClone) => ({ ...clone.env, E2E_NESTED: "1" });

/** Runs `vp run <command>`. */
export async function check(
  clone: TemporaryClone,
  command: string,
  folder = clone.path,
  args: string[] = [],
): Promise<Result> {
  // These two start the app of the browser tests. `verify:tooling` starts none when nested.
  const stacks = ["verify", "verify:browser"].includes(command) ? await reserveStacks() : undefined;
  try {
    const env = checkEnv(clone);
    // Plain `verify` runs every check. A hanging smaller one is found sooner.
    const minutes = command === "verify" ? 25 : 15;
    return await execute(folder, "vp", ["run", command, ...args], { env, minutes });
  } finally {
    stacks?.release();
  }
}

export interface TestRun {
  project: string;
  /** The file and title, which name the test. */
  name: string;
  /** "expected" when it passed. */
  status: string;
}

interface Suite {
  suites?: Suite[];
  specs?: { file: string; title: string; tests: { projectName: string; status: string }[] }[];
}

/** The tests in a JSON report of Playwright. */
export function testsOf(report: string): TestRun[] {
  const found: TestRun[] = [];
  const visit = (suite: Suite) => {
    for (const { file, title, tests } of suite.specs ?? []) {
      for (const { projectName, status } of tests) {
        found.push({ project: projectName, name: `${file}: ${title}`, status });
      }
    }
    suite.suites?.forEach(visit);
  };
  (JSON.parse(report).suites as Suite[]).forEach(visit);
  return found;
}

const reports = (clone: TemporaryClone) => join(clone.path, "tests/e2e/playwright-report");

export function removeReports(clone: TemporaryClone): void {
  rmSync(reports(clone), { recursive: true, force: true });
}

/** The tests of every nested run since the reports were removed. */
export function testsThatRan(clone: TemporaryClone): TestRun[] {
  if (!existsSync(reports(clone))) return [];
  return readdirSync(reports(clone))
    .filter((file) => file.startsWith("nested-"))
    .flatMap((file) => testsOf(readFileSync(join(reports(clone), file), "utf8")));
}

/** The command failed, and said all of this. */
export function expectFailure(
  { code, output }: Result,
  command: string,
  ...said: (string | RegExp)[]
): void {
  const end = `"vp run ${command}" printed at the end:\n${output.slice(-4000)}`;
  expect(code, `"vp run ${command}" ran out of time or did not start. ${end}`).not.toBeNull();
  expect(code, `exit code of "vp run ${command}". ${end}`).not.toBe(0);
  const missing = said.filter((one) =>
    typeof one === "string" ? !output.includes(one) : !one.test(output),
  );
  expect(missing.map(String), `not in the output. ${end}`).toEqual([]);
}

/** What EF Core says when the model and the migrations differ. */
export const pendingModelChanges = /pending model changes|changes have been made to the model/i;

export const dbContext = "apps/api/src/LightsOut.Api/Data/AppDbContext.cs";
export const modelSnapshot =
  "apps/api/src/LightsOut.Api/Data/Migrations/AppDbContextModelSnapshot.cs";

/** Changes the database model: a new table with only an id. */
export function addTable(folder: string, name: string): void {
  write(
    folder,
    `apps/api/src/LightsOut.Api/Data/${name}.cs`,
    `namespace LightsOut.Api.Data;

public class ${name}
{
    public int Id { get; set; }
}
`,
  );
  const table = `    public DbSet<${name}> ${name}Rows => Set<${name}>();\n`;
  edit(folder, dbContext, (text) =>
    /\}\s*$/.test(text)
      ? text.replace(/\}\s*$/, `${table}}\n`)
      : text.replace(/;\s*$/, `\n{\n${table}}\n`),
  );
}
