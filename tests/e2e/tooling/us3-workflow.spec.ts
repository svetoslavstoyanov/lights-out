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

// The checks on pull requests, as plan.md ("Checks on pull requests") describes them.

// The YAML parser that the API client's generator already brings. It has no types of its own.
const yaml = createRequire(import.meta.url)("js-yaml") as { load(text: string): unknown };

const workflowFile = ".github/workflows/checks.yml";

/** The jobs that run the same command as the developer: `vp run verify:<job>`. */
const checkJobs = ["web", "api", "browser", "tooling", "generated", "secrets"];
const allJobs = [...checkJobs, "release-source"];

/** The tooling tests are slow, so their job runs in this many parts, each on its own runner. */
const parts = 3;
const partCommand =
  /^vp run verify:tooling --shard=["']?\$\{\{ ?matrix\.([\w-]+) ?\}\}["']?\/3["']?$/;

interface Step {
  run?: string;
  uses?: string;
  if?: unknown;
  with?: Record<string, unknown>;
}

interface Job {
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

  // The tooling job passes its part on, which the next test checks.
  const wrong = checkJobs.filter(
    (name) =>
      !commandLines(jobs[name] ?? {}).some((line) =>
        name === "tooling" ? partCommand.test(line) : line === `vp run verify:${name}`,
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

test("US3-AS1 the tooling job runs all three parts, and a failed one stops no other", () => {
  const job = workflow().jobs.tooling ?? {};
  const commands = commandLines(job).filter((line) => line.includes("verify:tooling"));
  expect(commands, "lines that run verify:tooling").toEqual([expect.stringMatching(partCommand)]);

  const [, part] = commands[0].match(partCommand)!;
  const matrix = job.strategy?.matrix ?? {};
  // Another key would repeat parts, and `include` or `exclude` could change which ones run.
  expect(Object.keys(matrix), "keys of the matrix").toEqual([part]);
  const values = Array.isArray(matrix[part]) ? matrix[part].map(Number) : [];
  const all = Array.from({ length: parts }, (_, index) => index + 1);
  expect(values.toSorted(), `values of matrix.${part}`).toEqual(all);
  expect(job.strategy?.["fail-fast"], "fail-fast").toBe(false);
});

test("US3-AS4 nothing lets a failed or left out check count as passed", () => {
  const parsed = workflow();

  expect(keys(parsed)).not.toContain("continue-on-error");
  for (const name of checkJobs) {
    const job = parsed.jobs[name] ?? {};
    expect(job.if, `condition of the job ${name}`).toBeUndefined();
    const conditions = (job.steps ?? [])
      .filter((step) => step.run?.includes("vp run verify:"))
      .map((step) => step.if)
      .filter((condition) => condition !== undefined);
    expect(conditions, `conditions of the check in the job ${name}`).toEqual([]);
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
