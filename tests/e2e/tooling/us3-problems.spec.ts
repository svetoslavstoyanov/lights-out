import { randomInt } from "node:crypto";
import { rmSync } from "node:fs";
import { join } from "node:path";
import { expect } from "@playwright/test";
import type { TemporaryClone } from "../support/clone.ts";
import type { Result } from "../support/commands.ts";
import { install, test } from "../support/prepared.ts";
import {
  addTable,
  andRestore,
  check,
  commit,
  edit,
  expectFailure,
  git,
  pendingModelChanges,
  write,
} from "../support/verify.ts";

// The problems of quickstart.md section 5, each in a temporary clone, never in this checkout.
// Outdated generated code is not here: us4-outdated.spec.ts has it.

/** A made-up file with one problem. Its name is in no other file, so the output can be searched. */
interface Problem {
  path: string;
  text: string;
  /** What the output must say besides the file's name. */
  says?: string;
}

const web = {
  formatting: {
    path: "apps/web/src/lib/us3-bad-format.ts",
    text: "export const    spaced   =    1\n",
  },
  lint: {
    path: "apps/web/src/lib/us3-lint-error.ts",
    text: "export function stop(): void {\n  debugger;\n}\n",
  },
  type: {
    path: "apps/web/src/lib/us3-type-error.ts",
    text: 'export const count: number = "one";\n',
  },
  unitTest: {
    path: "apps/web/src/lib/us3-failing.test.ts",
    text: `import { expect, test } from "vite-plus/test";

test("made-up failing unit test", () => {
  expect(1).toBe(2);
});
`,
    says: "made-up failing unit test",
  },
} satisfies Record<string, Problem>;

const api = {
  formatting: {
    path: "apps/api/src/LightsOut.Api/Us3BadFormat.cs",
    text: `namespace LightsOut.Api;

internal static class Us3BadFormat
{
        public   static int One( )   =>    1;
}
`,
  },
  analyzer: {
    path: "apps/api/src/LightsOut.Api/Us3AnalyzerWarning.cs",
    // CA2200: throwing the caught exception again loses where it came from.
    text: `namespace LightsOut.Api;

internal static class Us3AnalyzerWarning
{
    public static void Run(Action action)
    {
        try
        {
            action();
        }
        catch (InvalidOperationException error)
        {
            throw error;
        }
    }
}
`,
    says: "CA2200",
  },
  test: {
    path: "apps/api/tests/LightsOut.Api.Tests/Us3FailingTests.cs",
    text: `namespace LightsOut.Api.Tests;

public class Us3FailingTests
{
    [Fact]
    public void MadeUpFailingTest() => Assert.Fail("made-up failure");
}
`,
    says: "made-up failure",
  },
} satisfies Record<string, Problem>;

const tooling = {
  // Named like a helper test, because the run inside the clone leaves the slow tests out.
  path: "tests/e2e/tooling/us3-failing-helper.spec.ts",
  text: `import { expect, test } from "@playwright/test";

test("made-up failing test of a command", () => {
  expect(1).toBe(2);
});
`,
  says: "made-up failing test of a command",
} satisfies Problem;

const fileName = (path: string) => path.slice(path.lastIndexOf("/") + 1);

const said = ({ path, says }: Problem) => [fileName(path), ...(says ? [says] : [])];

/**
 * A made-up token in the format of a GitHub personal access token, for the rule `github-pat` of
 * Gitleaks. It is new and random each time, so it belongs to no account, and it is built from
 * parts, so that no scanner finds a key in this file.
 */
function madeUpToken(): string {
  const characters = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";
  const body = Array.from({ length: 36 }, () => characters[randomInt(characters.length)]);
  return ["gh", "p", "_", ...body].join("");
}

const secretFile = "apps/web/src/lib/us3-made-up-key.ts";
const secretText = (token: string) => `export const token = "${token}";\n`;

/** The command fails and names the file, without repeating the secret. */
function expectSecretFound(
  result: Result,
  command: string,
  token: string,
  ...others: (string | RegExp)[]
): void {
  expectFailure(result, command, fileName(secretFile), ...others);
  // Not through `toContain`, which would print the whole output again.
  expect(result.output.includes(token), `"vp run ${command}" printed the secret`).toBe(false);
}

/** Adds one problem, commits it, and expects the command to fail and name the file. */
async function catches(clone: TemporaryClone, command: string, problem: Problem): Promise<void> {
  await andRestore(clone, async () => {
    write(clone.path, problem.path, problem.text);
    await commit(clone, "a problem");
    expectFailure(await check(clone, command), command, ...said(problem));
  });
}

// Each test restores its clone, and every worker has its own, so they need not wait for each other.
// It also lets `--shard` divide this slow file, but only where one part ends inside it (see
// us5-agents.spec.ts).
test.describe.configure({ mode: "parallel" });

test.beforeEach(() => test.setTimeout(20 * 60_000));

for (const [kind, problem] of [
  ["bad formatting", web.formatting],
  ["a lint error", web.lint],
  ["a type error", web.type],
  ["a failing unit test", web.unitTest],
] as const) {
  test(`US3-AS2 SC-004 ${kind} in the web app fails verify:web`, async ({ prepared }) => {
    await catches(prepared, "verify:web", problem);
  });
}

for (const [kind, problem] of [
  ["bad formatting", api.formatting],
  ["an analyzer warning", api.analyzer],
  ["a failing test", api.test],
] as const) {
  test(`US3-AS2 SC-004 ${kind} in the API fails verify:api`, async ({ prepared }) => {
    await catches(prepared, "verify:api", problem);
  });
}

test("US3-AS2 SC-004 a button without a name fails verify:browser", async ({ prepared }) => {
  await andRestore(prepared, async () => {
    // After the page's content, so that only the accessibility check can object to it.
    edit(
      prepared.path,
      "apps/web/src/routes/status/+page.svelte",
      (text) => `${text}\n<button type="button"></button>\n`,
    );
    await commit(prepared, "a button without a name");

    // The page's source cannot be named by a test in a browser: the rule and the test file are.
    expectFailure(
      await check(prepared, "verify:browser"),
      "verify:browser",
      "button-name",
      "us2-accessibility.spec.ts",
    );
  });
});

test("US3-AS2 a failing test of the commands fails verify:tooling", async ({ prepared }) => {
  await catches(prepared, "verify:tooling", tooling);
});

test("US3-AS2 SC-004 a database model change without a migration fails verify:generated", async ({
  prepared,
}) => {
  await andRestore(prepared, async () => {
    addTable(prepared.path, "Us3Team");
    await commit(prepared, "a model change without a migration");

    expectFailure(
      await check(prepared, "verify:generated"),
      "verify:generated",
      pendingModelChanges,
    );
  });
});

test("US3-AS2 SC-004 a made-up key fails verify:secrets", async ({ prepared }) => {
  const token = madeUpToken();
  await andRestore(prepared, async () => {
    write(prepared.path, secretFile, secretText(token));
    await commit(prepared, "add a key");

    expectSecretFound(await check(prepared, "verify:secrets"), "verify:secrets", token);
  });
});

test("US3-AS2 SC-004 a key that was committed and removed again still fails verify:secrets", async ({
  prepared,
}) => {
  const token = madeUpToken();
  await andRestore(prepared, async () => {
    write(prepared.path, secretFile, secretText(token));
    await commit(prepared, "add a key");
    rmSync(join(prepared.path, secretFile));
    await commit(prepared, "remove the key");

    expectSecretFound(await check(prepared, "verify:secrets"), "verify:secrets", token);
  });
});

test("US3-AS2 verify:secrets also works in a git worktree and finds a key there", async ({
  prepared,
}) => {
  const worktree = join(prepared.directory, "us3-secrets");
  await git(prepared, prepared.path, "worktree", "add", "--quiet", "-b", "us3-secrets", worktree);
  try {
    await install(worktree, prepared.env);
    const clean = await check(prepared, "verify:secrets", worktree);
    expect(clean.code, `without a key:\n${clean.output.slice(-3000)}`).toBe(0);

    const token = madeUpToken();
    write(worktree, secretFile, secretText(token));
    await commit(prepared, "add a key", worktree);
    expectSecretFound(await check(prepared, "verify:secrets", worktree), "verify:secrets", token);
  } finally {
    await git(prepared, prepared.path, "worktree", "remove", "--force", worktree);
    await git(prepared, prepared.path, "branch", "--quiet", "--delete", "--force", "us3-secrets");
  }
});

test("US3-AS3 one run of verify shows every failure, not only the first", async ({ prepared }) => {
  // It runs all of `vp run verify`, whose own limit is 25 minutes, and prepares problems first.
  test.setTimeout(30 * 60_000);

  // The analyzer warning is left out: it stops the build, so the API's tests could not run.
  const problems: Problem[] = [...Object.values(web), api.formatting, api.test, tooling];
  const token = madeUpToken();

  await andRestore(prepared, async () => {
    for (const { path, text } of problems) write(prepared.path, path, text);
    write(prepared.path, secretFile, secretText(token));
    addTable(prepared.path, "Us3Team");
    await commit(prepared, "problems of every kind");

    expectSecretFound(
      await check(prepared, "verify"),
      "verify",
      token,
      ...problems.flatMap(said),
      pendingModelChanges,
    );
  });
});
