import { existsSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { createRequire } from "node:module";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { expect } from "@playwright/test";
import {
  cleanEnvironment,
  execute,
  repositoryRoot,
  run,
  type Result,
} from "../support/commands.ts";
// Also for the tests that need no clone, which then get none. `--shard` cuts the list of tests into
// parts with about the same number of tests, not the same duration. A file stays in one part,
// except in parallel mode. The list has the files that use Playwright's own `test` first, then
// those that use this one, each group by file name. So this import, the file names and the number
// of tests decide which part a test runs in. `--list --shard=1/3` shows it.
import { test } from "../support/prepared.ts";
import {
  andRestore,
  check,
  checkEnv,
  removeReports,
  testsOf,
  testsThatRan,
} from "../support/verify.ts";
import { runJob, type Change, type PullRequest, type RunnableJob } from "../support/workflow.ts";

// The checks on pull requests, as specs/001-project-setup/plan.md ("Checks on pull requests")
// describes them, changed by specs/004-technical-cleanup/contracts/checks.md.

// The YAML parser that the API client's generator already brings. It has no types of its own.
const yaml = createRequire(import.meta.url)("js-yaml") as { load(text: string): unknown };

const workflowFile = ".github/workflows/checks.yml";

/** The jobs that run the same command as the developer: `vp run verify:<job>`. */
const checkJobs = ["web", "api", "browser", "tooling", "generated", "secrets"];
const allJobs = [...checkJobs, "release-source"];

/** The slow jobs run in parts, each on its own runner: `<job> (<part>)` on GitHub. */
const partsOf: Record<string, number> = { browser: 2, tooling: 3 };
const parts = partsOf.tooling;

/** The line that runs one part of a job, with the key of the matrix in it. */
const partCommand = (job: string) =>
  new RegExp(
    `^vp run verify:${job} --shard=["']?\\$\\{\\{ ?matrix\\.([\\w-]+) ?\\}\\}["']?/${partsOf[job]}["']?$`,
  );

interface Step {
  run?: string;
  uses?: string;
  if?: unknown;
  with?: Record<string, unknown>;
}

interface Job {
  name?: unknown;
  env?: Record<string, unknown>;
  steps?: Step[];
  uses?: string;
  if?: unknown;
  needs?: unknown;
  permissions?: unknown;
  secrets?: unknown;
  strategy?: { "fail-fast"?: unknown; matrix?: Record<string, unknown> };
}

interface Workflow {
  on?: unknown;
  permissions?: unknown;
  env?: Record<string, unknown>;
  jobs?: Record<string, Job>;
}

function workflow(): Workflow & { jobs: Record<string, Job> } {
  const path = join(repositoryRoot, workflowFile);
  expect(existsSync(path), `${workflowFile} exists`).toBe(true);
  const parsed = yaml.load(readFileSync(path, "utf8")) as Workflow;
  expect(parsed.jobs, `jobs in ${workflowFile}`).toBeDefined();
  return parsed as Workflow & { jobs: Record<string, Job> };
}

/** The lines of every script of a job, without the spaces around and between words. */
const commandLines = (job: Job) =>
  (job.steps ?? []).flatMap((step) =>
    (step.run ?? "").split("\n").map((line) => line.trim().split(/\s+/).join(" ")),
  );

/** Every text anywhere inside a value. */
function texts(value: unknown): string[] {
  if (typeof value === "string") return [value];
  if (value && typeof value === "object") return Object.values(value).flatMap(texts);
  return [];
}

function keys(value: unknown): string[] {
  if (!value || typeof value !== "object") return [];
  return [...Object.keys(value), ...Object.values(value).flatMap(keys)];
}

test("US3-AS1 FR-014 the workflow has exactly the seven jobs, which run at the same time", () => {
  const { jobs } = workflow();

  expect(Object.keys(jobs).toSorted()).toEqual(allJobs.toSorted());
  const waiting = Object.keys(jobs).filter((name) => jobs[name].needs !== undefined);
  expect(waiting, "jobs that wait for another").toEqual([]);
});

test("US3-AS1 FR-014 every pull request into develop and main is checked", () => {
  const { on } = workflow();
  const events = typeof on === "string" ? [on] : Array.isArray(on) ? on : Object.keys(on ?? {});

  expect(events).toContain("pull_request");
  // It would run a fork's code with this repository's rights.
  expect(events).not.toContain("pull_request_target");

  const filter = (!Array.isArray(on) && typeof on === "object" ? on : {}) as {
    pull_request?: Record<string, unknown> | null;
  };
  const only = filter.pull_request ?? {};
  // A skipped required check stays pending, and a skipped optional one checks nothing.
  expect(Object.keys(only)).not.toContain("paths");
  expect(Object.keys(only)).not.toContain("paths-ignore");
  expect(Object.keys(only)).not.toContain("branches-ignore");
  if (only.branches) expect(only.branches).toEqual(expect.arrayContaining(["develop", "main"]));
});

test("US3-AS3 each check job runs the same command as verify does locally", () => {
  const { jobs } = workflow();

  // A job in parts passes its part on, which the next test checks.
  const wrong = checkJobs.filter(
    (name) =>
      !commandLines(jobs[name] ?? {}).some((line) =>
        name in partsOf ? partCommand(name).test(line) : line === `vp run verify:${name}`,
      ),
  );
  expect(wrong, "jobs without a line `vp run verify:<job>`").toEqual([]);

  const scripts = JSON.parse(readFileSync(join(repositoryRoot, "package.json"), "utf8")).scripts;
  const commands = ["verify", ...checkJobs.map((name) => `verify:${name}`)];
  expect(
    commands.filter((command) => !scripts[command]),
    "commands that package.json does not have",
  ).toEqual([]);
});

for (const [name, count] of Object.entries(partsOf)) {
  test(`US1-AS4 the ${name} job reports ${count} parts, and a failed one stops no other`, () => {
    const job = workflow().jobs[name] ?? {};
    const commands = commandLines(job).filter((line) => line.includes(`verify:${name}`));
    expect(commands, `lines that run verify:${name}`).toEqual([
      expect.stringMatching(partCommand(name)),
    ]);

    const [, part] = commands[0].match(partCommand(name))!;
    const matrix = job.strategy?.matrix ?? {};
    // Another key would repeat parts, and `include` or `exclude` could change which ones run.
    expect(Object.keys(matrix), "keys of the matrix").toEqual([part]);
    const values = Array.isArray(matrix[part]) ? matrix[part].map(Number) : [];
    const all = Array.from({ length: count }, (_, index) => index + 1);
    expect(values.toSorted(), `values of matrix.${part}`).toEqual(all);
    expect(job.strategy?.["fail-fast"], "fail-fast").toBe(false);
    // With a name of its own, GitHub would not report `<job> (<part>)`, which the rules require.
    expect(job.name, "name of the job").toBeUndefined();
  });
}

test("US3-AS4 US1-AS4 nothing lets a failed or left out check count as passed", () => {
  const parsed = workflow();

  expect(keys(parsed)).not.toContain("continue-on-error");
  for (const name of checkJobs) {
    const job = parsed.jobs[name] ?? {};
    // A skipped job of a matrix reports no `<job> (1)`, which a pull request would wait for.
    expect(job.if, `condition of the job ${name}`).toBeUndefined();
    // The steps of `tooling` may be left out, as the tests below describe.
    if (name === "tooling") continue;
    const conditions = (job.steps ?? [])
      .filter((step) => step.run?.includes("vp run verify:"))
      .map((step) => step.if)
      .filter((condition) => condition !== undefined);
    expect(conditions, `conditions of the check in the job ${name}`).toEqual([]);
  }
});

// ---------------------------------------------------------------------------------------------
// When the tooling tests run (specs/004-technical-cleanup/contracts/checks.md)

/** What the `tooling` job would do for this pull request: "runs" or "left out". */
function toolingFor(pullRequest: PullRequest) {
  const parsed = workflow();
  const job = (parsed.jobs.tooling ?? {}) as RunnableJob;
  const { work, log } = runJob(job, pullRequest, { env: parsed.env, matrix: { part: 2 } });
  const setUp = work.some((script) => script.includes("scripts/setup.ts"));
  const checked = work.some((script) => script.includes("vp run verify:tooling --shard=2/3"));
  // Installing without checking, or the other way round, is neither.
  const did = setUp && checked ? "runs" : !setUp && !checked ? "left out" : work.join("; ");
  return { did, log };
}

function expectTooling(name: string, pullRequest: PullRequest, expected: "runs" | "left out") {
  const { did, log } = toolingFor(pullRequest);
  expect.soft(did, `${name}\n${log}`).toBe(expected);
}

const into = (...commits: Change[]): PullRequest => ({ base: "develop", commits });
const write = (...paths: string[]): Change => paths.map((path) => ({ write: path }));
const productChange = write("apps/web/src/routes/+page.svelte");

const covered = [
  "scripts/verify.ts",
  "scripts/new/deeper.ts",
  ".github/workflows/checks.yml",
  ".github/actions/new/action.yml",
  "tests/e2e/tooling/new.spec.ts",
  "tests/e2e/support/new.ts",
  "package.json",
  "pnpm-lock.yaml",
  "pnpm-workspace.yaml",
  "vite.config.ts",
  "apps/api/global.json",
  "compose.yaml",
  ".env.example",
  ".gitleaks.toml",
  "tests/e2e/playwright.config.ts",
  "tests/e2e/package.json",
  "tsconfig.json",
  "eslint.config.js",
  ".node-version",
  ".worktreeinclude",
  ".mcp.json",
  ".claude/agents/new.md",
  ".specify/templates/overrides/new.md",
  "CLAUDE.md",
];

/** Product files, among them some whose names are close to those of covered ones. */
const uncovered = [
  "apps/web/src/routes/+page.svelte",
  "apps/web/package.json",
  "apps/web/vite.config.ts",
  "apps/web/scripts/new.ts",
  "apps/api/src/LightsOut.Api/Program.cs",
  "apps/api/tests/LightsOut.Api.Tests/NewTests.cs",
  "packages/ui/package.json",
  "tests/e2e/browser/new.spec.ts",
  "tests/e2e/outage/new.spec.ts",
  "docs/scripts.md",
  "specs/004-technical-cleanup/tasks.md",
  "apps/web/tsconfig.json",
  ".specify/memory/constitution.md",
];

test("US1-AS2 FR-002 the tooling steps run for a change of a covered file, and for no other", () => {
  test.setTimeout(3 * 60_000);
  for (const path of covered) {
    expectTooling(`a change of ${path}`, into(write(path)), "runs");
  }
  expectTooling("only product files", into(write(...uncovered)), "left out");
  expectTooling("one covered file among others", into(write(...uncovered, "scripts/a.ts")), "runs");
  expectTooling(
    "a covered file in the first of two commits",
    into(write("scripts/a.ts"), productChange),
    "runs",
  );
  expectTooling("a removed covered file", into([{ remove: "scripts/old.ts" }]), "runs");
  expectTooling(
    "a covered file moved to another place",
    into([{ move: "tests/e2e/support/old.ts", to: "apps/web/src/lib/moved.ts" }]),
    "runs",
  );
  expectTooling(
    "a removed product file",
    into([{ remove: "apps/web/src/lib/old.ts" }]),
    "left out",
  );
});

test("FR-002 a pull request into main runs the tooling steps, whatever it changes", () => {
  expectTooling("into develop", { base: "develop", commits: [productChange] }, "left out");
  expectTooling("into main", { base: "main", commits: [productChange] }, "runs");
});

test("FR-002 the tooling steps run when the changed files cannot be found out", () => {
  const pullRequest: PullRequest = { base: "develop", commits: [productChange] };
  expectTooling("with a working git", pullRequest, "left out");
  for (const brokenGit of ["every comparison", "every command"] as const) {
    expectTooling(`when ${brokenGit} of git fails`, { ...pullRequest, brokenGit }, "runs");
  }
});

test("US3 the secrets job reads the whole history, not only the last commit", () => {
  const steps = workflow().jobs.secrets?.steps ?? [];
  const checkout = steps.find((step) => step.uses?.startsWith("actions/checkout@"));

  expect(checkout?.with?.["fetch-depth"], "fetch-depth of actions/checkout").toBe(0);
});

test("FR-015 the release-source job runs the branch check", () => {
  const job = workflow().jobs["release-source"] ?? {};

  expect(commandLines(job)).toContain("node scripts/release-source.ts");
});

test("US3 every action is pinned to a full commit hash", () => {
  const { jobs } = workflow();
  const used = Object.values(jobs)
    .flatMap((job) => [job.uses, ...(job.steps ?? []).map((step) => step.uses)])
    .filter((uses) => uses !== undefined);

  expect(used.length, "actions in the workflow").toBeGreaterThan(0);
  expect(used.filter((uses) => !/^\.\/|@[0-9a-f]{40}$|@sha256:[0-9a-f]{64}$/.test(uses))).toEqual(
    [],
  );
});

const readOnly = (permissions: unknown) =>
  permissions === "read-all" ||
  (typeof permissions === "object" &&
    permissions !== null &&
    Object.values(permissions).every((level) => level === "read" || level === "none"));

test("US3 the workflow can only read, and uses no secrets", () => {
  const parsed = workflow();
  // Without this, the token has the rights that the repository gives by default.
  expect(readOnly(parsed.permissions), "permissions of the workflow are read-only").toBe(true);
  for (const [name, job] of Object.entries(parsed.jobs)) {
    if (job.permissions !== undefined) {
      expect(readOnly(job.permissions), `permissions of the job ${name} are read-only`).toBe(true);
    }
    expect(job.secrets, `secrets passed on by the job ${name}`).toBeUndefined();
  }
  const used = texts(parsed).filter((text) =>
    /\$\{\{[^}]*\bsecrets\b|\bsecrets\.[A-Z_]/.test(text),
  );
  expect(used, "uses of secrets").toEqual([]);
});

const own = "lights-out-owner/lights-out";
const fork = "somebody-else/lights-out";

/**
 * Runs the branch check as GitHub would for a pull request: with the event in a file that
 * GITHUB_EVENT_PATH names, and the variables that GitHub sets besides it.
 */
async function releaseSource(base: string, head: string, from: string | null): Promise<Result> {
  const script = "scripts/release-source.ts";
  // A missing script also ends with an error, which must not count as a refusal.
  expect(existsSync(join(repositoryRoot, script)), `${script} exists`).toBe(true);
  const folder = mkdtempSync(join(tmpdir(), "lights-out-test-"));
  try {
    const event = join(folder, "event.json");
    writeFileSync(
      event,
      JSON.stringify({
        pull_request: {
          base: { ref: base, repo: { full_name: own } },
          // GitHub sends no repository when the fork was deleted.
          head: { ref: head, repo: from === null ? null : { full_name: from } },
        },
        repository: { full_name: own },
      }),
    );
    const env = cleanEnvironment({
      GITHUB_ACTIONS: "true",
      GITHUB_EVENT_NAME: "pull_request",
      GITHUB_EVENT_PATH: event,
      GITHUB_REPOSITORY: own,
      GITHUB_BASE_REF: base,
      GITHUB_HEAD_REF: head,
    });
    return await execute(repositoryRoot, "node", [script], { env, minutes: 1 });
  } finally {
    rmSync(folder, { recursive: true, force: true });
  }
}

for (const [name, base, head, from] of [
  ["develop into main", "main", "develop", own],
  ["a feature branch into develop", "develop", "001-project-setup", own],
  ["a fork's branch into develop", "develop", "fix", fork],
] as const) {
  test(`FR-015 the branch check accepts ${name}`, async () => {
    const { code, output } = await releaseSource(base, head, from);

    expect(code, output).toBe(0);
  });
}

for (const [name, head, from] of [
  ["a feature branch", "001-project-setup", own],
  ["a branch whose name only starts like develop", "develop-2", own],
  ["a branch whose name only ends like develop", "fix/develop", own],
  ["a fork's branch that is also named develop", "develop", fork],
  ["a branch of a deleted fork", "develop", null],
] as const) {
  test(`FR-015 the branch check refuses ${name} as the source for main`, async () => {
    const { code, output } = await releaseSource("main", head, from);

    expect(code, output).not.toBe(0);
    expect(output, "the only branch that is allowed").toContain("develop");
  });
}

test("FR-015 the branch check fails when it cannot read the pull request", async () => {
  const script = "scripts/release-source.ts";
  expect(existsSync(join(repositoryRoot, script)), `${script} exists`).toBe(true);
  const env = cleanEnvironment({ GITHUB_ACTIONS: "true", GITHUB_EVENT_NAME: "pull_request" });
  for (const name of ["GITHUB_EVENT_PATH", "GITHUB_BASE_REF", "GITHUB_HEAD_REF"]) delete env[name];

  const { code, output } = await execute(repositoryRoot, "node", [script], { env, minutes: 1 });

  expect(code, output).not.toBe(0);
});

const toolingProject = ["node_modules/@playwright/test/cli.js", "test", "--project=tooling"];

test("US3-AS3 the three parts of verify:tooling together run every tooling test once", async ({
  prepared,
}) => {
  test.setTimeout(20 * 60_000);

  await andRestore(prepared, async () => {
    // Inside the clone there are only the few helper tests.
    const list = await run(
      join(prepared.path, "tests/e2e"),
      "node",
      [...toolingProject, "--list", "--reporter=json"],
      { env: checkEnv(prepared) },
    );
    const all = testsOf(list).map(({ name }) => name);
    // With fewer, a part has no test, and with one, a part is the whole project.
    expect(all.length, "tooling tests in the clone").toBeGreaterThanOrEqual(parts);

    const ran: string[] = [];
    for (let part = 1; part <= parts; part++) {
      removeReports(prepared);
      const shard = `--shard=${part}/${parts}`;
      // Test by test, not file by file: otherwise one part can get both of the files with helper
      // tests, depending on how many tests each of them has.
      const options = [shard, "--fully-parallel"];
      const { code, output } = await check(prepared, "verify:tooling", prepared.path, options);
      expect(code, `verify:tooling ${shard}:\n${output.slice(-4000)}`).toBe(0);

      const tests = testsThatRan(prepared);
      expect(tests.length, `part ${part} is not the whole project`).toBeLessThan(all.length);
      expect(tests.filter(({ status }) => status === "unexpected")).toEqual([]);
      ran.push(...tests.map(({ name }) => name));
    }
    expect(ran.toSorted(), "tests of the three parts together").toEqual(all.toSorted());
  });
});

const browserProjects = ["--project=browser", "--project=outage"];

const names = (tests: { project: string; name: string }[], project: string) =>
  tests
    .filter((one) => one.project === project)
    .map(({ name }) => name)
    .toSorted();

test("US1-AS1 the two parts of verify:browser together run every browser test, each only its own", async ({
  prepared,
}) => {
  test.setTimeout(20 * 60_000);

  await andRestore(prepared, async () => {
    const list = await run(
      join(prepared.path, "tests/e2e"),
      "node",
      ["node_modules/@playwright/test/cli.js", "test", ...browserProjects].concat(
        "--list",
        "--reporter=json",
      ),
      { env: checkEnv(prepared) },
    );
    const all = testsOf(list);

    const ran: { project: string; name: string }[] = [];
    for (let part = 1; part <= partsOf.browser; part++) {
      removeReports(prepared);
      const shard = `--shard=${part}/${partsOf.browser}`;
      // Only listed, because running them takes as long as the whole job.
      const options = [shard, "--list"];
      const { code, output } = await check(prepared, "verify:browser", prepared.path, options);
      expect(code, `verify:browser ${shard} --list:\n${output.slice(-4000)}`).toBe(0);

      const tests = testsThatRan(prepared);
      expect
        .soft(tests.length, `part ${part} has some of the tests`)
        .toBeGreaterThan(all.length / 4);
      expect
        .soft(tests.length, `part ${part} has not almost all of them`)
        .toBeLessThan((all.length * 3) / 4);
      ran.push(...tests);
    }

    expect(names(ran, "browser"), "browser tests of both parts").toEqual(names(all, "browser"));
    // The few tests of stopped services may run in both parts.
    expect([...new Set(names(ran, "outage"))], "outage tests of both parts").toEqual(
      names(all, "outage"),
    );
  });
});

// "@alone", because its login tests measure times: `verify:tooling` runs it after the other tooling
// tests (scripts/verify.ts).
test(
  "US3-AS1 US3-AS3 verify passes on a clean clone, with the browser tests",
  { tag: "@alone" },
  async ({ prepared }, testInfo) => {
    test.setTimeout(30 * 60_000);
    removeReports(prepared);

    await andRestore(prepared, async () => {
      const { code, output } = await check(prepared, "verify");

      // The lines and the end below do not say why a test failed, such as the times that it measured.
      // Playwright's report, which GitHub keeps after a failure, has the whole output.
      if (code !== 0) {
        await testInfo.attach("vp run verify", { body: output, contentType: "text/plain" });
      }
      // The end alone rarely names the test that failed, so its lines are repeated first.
      const failures = output
        .split("\n")
        .filter((line) => /^\s*(failed \S|\[FAIL\]|✘|× |FAIL )/.test(line))
        .join("\n");
      expect(
        code,
        `"vp run verify" failed:\n${failures}\nAt the end:\n${output.slice(-6000)}`,
      ).toBe(0);
      const passed = testsThatRan(prepared).filter(({ status }) => status === "expected");
      expect([...new Set(passed.map(({ project }) => project))]).toEqual(
        expect.arrayContaining(["browser", "outage", "tooling"]),
      );
    });
  },
);
