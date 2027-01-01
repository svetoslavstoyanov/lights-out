// Runs the checks of a pull request: vp run verify
// One part of them, as in one job there: vp run verify:web, verify:api, verify:browser
// [--shard=1/2], verify:tooling [--shard=1/3], verify:generated or verify:secrets
import { execFileSync } from "node:child_process";
import { closeSync, mkdtempSync, openSync, readFileSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { runEf } from "./database.ts";
import { generatedPaths } from "./generate.ts";
import { checkGenerated } from "./outdated.ts";
import { isStopping, run, runCommand, startProgram } from "./programs.ts";
import { loadAppSettings, root } from "./settings.ts";
import { testGrace } from "./test-e2e.ts";

export interface Step {
  name: string;
  /** Fails when the check does. */
  run: () => Promise<void>;
  /** The name of an earlier step, without which this one makes no sense. */
  needs?: string;
}

interface Result {
  name: string;
  passed: boolean;
  seconds: number;
}

const api = join(root, "apps/api");

// The version and its content: a tag alone can be moved to another image.
const gitleaks =
  "ghcr.io/gitleaks/gitleaks:v8.30.1@sha256:c00b6bd0aeb3071cbcb79009cb16a60dd9e0a7c60e2be9ab65d25e6bc8abbb7f";

// After Ctrl+C, the browser and tooling tests may clean up for `testGrace`. Then their command stops
// the services it started, for which Docker allows 10 seconds. Whatever waits for it needs longer.
const grace = testGrace + 15_000;

/**
 * The two runs of Playwright for the browser tests. In one run, `outage` depends on `browser`, and
 * Playwright does not cut a dependency into parts, so with `--shard` one part would get every
 * browser test. Here `outage` still runs after `browser`, with the one worker of its project.
 */
export function browserRuns(args: string[]) {
  return [
    { name: "browser tests", args: ["--project=browser", ...args], env: {} },
    {
      name: "tests with a stopped service",
      args: [
        "--project=outage",
        "--no-deps",
        // `--shard` can leave a part without any of these few tests.
        "--pass-with-no-tests",
        // Each run empties its folders when it starts, so the second has its own.
        "--output=test-results/outage",
        ...args,
      ],
      env: { PLAYWRIGHT_HTML_OUTPUT_DIR: "playwright-report/outage" },
    },
  ];
}

/** The tag of a tooling test that measures times, so no other tooling test may run beside it. */
const alone = "@alone";

/**
 * The two runs of Playwright for the tooling tests: all without the tag, then those with it, with
 * one worker. Each run empties its folders when it starts, so the second has its own.
 */
export function toolingRuns(args: string[]) {
  const options = ["--project=tooling", ...args];
  return [
    { name: "tests of the commands", args: [...options, `--grep-invert=${alone}`], env: {} },
    {
      name: "tests of the commands that run alone",
      // `--shard` gives a single test to the first part, so the other parts get none.
      args: [
        ...options,
        `--grep=${alone}`,
        "--workers=1",
        "--pass-with-no-tests",
        "--output=test-results/tooling-alone",
      ],
      env: { PLAYWRIGHT_HTML_OUTPUT_DIR: "playwright-report/alone" },
    },
  ];
}

/** Runs one of the installed tools or our scripts with Node, because `vp` is no program on Windows. */
const node =
  (file: string, ...args: string[]) =>
  () =>
    run(process.execPath, [file, ...args], { cwd: root, env: process.env, grace });
const vp = (...args: string[]) => node("node_modules/vite-plus/bin/vp", ...args);
const dotnet =
  (...args: string[]) =>
  () =>
    run("dotnet", args, { cwd: api, env: process.env });

/**
 * The arguments for Docker that search every commit of a checkout. The container gets only Git's own
 * folder, which a worktree shares with the main checkout, so it works the same in both.
 */
export function secretSearch(checkout: string): string[] {
  const [folder, commit] = execFileSync(
    "git",
    ["rev-parse", "--path-format=absolute", "--git-common-dir", "HEAD"],
    { cwd: checkout, encoding: "utf8" },
  )
    .trim()
    .split(/\r?\n/);
  const container = ["run", "--rm", "--init", "--network", "none"];
  const history = `type=bind,source=${folder},target=/repository.git,readonly`;
  // Git leaves out the changes of a merge by itself, so a key added in one would not be found.
  const commits = `--log-opts=--diff-merges=first-parent ${commit}`;
  // From the checkout, because Git's folder holds no files. Its one exception is explained in it.
  const config = `type=bind,source=${join(root, ".gitleaks.toml")},target=/gitleaks.toml,readonly`;
  const options = ["--config=/gitleaks.toml", "--no-banner", "--verbose", "--redact", commits];
  const mounts = ["--mount", history, "--mount", config];
  return [...container, ...mounts, gitleaks, "git", ...options, "/repository.git"];
}

/** One step for each run of Playwright. */
const playwright = (runs: ReturnType<typeof browserRuns>): Step[] =>
  runs.map(({ name, args, env }) => ({
    name,
    run: () =>
      run(process.execPath, ["scripts/test-e2e.ts", ...args], {
        cwd: root,
        env: { ...process.env, ...env },
        grace,
      }),
  }));

const findSecrets = () => run("docker", secretSearch(root), { cwd: root, env: process.env });

/** The steps of each part. `args` are options for Playwright. */
const parts: Record<string, (args: string[]) => Step[]> = {
  web: () => [
    // Not `vp check`, which leaves out the lint rules when the format is wrong.
    { name: "format", run: vp("fmt", "--check") },
    { name: "lint", run: vp("lint") },
    { name: "lint of Svelte files", run: node("node_modules/eslint/bin/eslint.js", ".") },
    { name: "colours in components", run: node("scripts/colours.ts") },
    { name: "types of scripts and tests", run: node("node_modules/typescript/bin/tsc") },
    { name: "types of apps and packages", run: vp("run", "-r", "check") },
    { name: "unit tests", run: vp("run", "test:unit") },
    { name: "build", run: vp("run", "@lights-out/web#build") },
    { name: "page size", run: node("scripts/page-size.ts"), needs: "build" },
    { name: "email texts", run: node("scripts/email-texts.ts"), needs: "build" },
  ],
  api: () => [
    { name: "format", run: dotnet("format", "--verify-no-changes") },
    { name: "build and analyzers", run: dotnet("build") },
    {
      name: "tests",
      run: node("scripts/test-api.ts", "--no-build"),
      needs: "build and analyzers",
    },
  ],
  browser: (args) => playwright(browserRuns(args)),
  tooling: (args) => playwright(toolingRuns(args)),
  generated: () => [
    // First, because building the API for the migrations may update its outdated description.
    {
      name: "generated files",
      run: () => checkGenerated(root, generatedPaths, node("scripts/generate.ts")),
    },
    {
      name: "migrations",
      run: async () => runEf(loadAppSettings(), "migrations", "has-pending-model-changes"),
    },
  ],
  secrets: () => [
    { name: "secrets", run: findSecrets },
    { name: "exception of the secret check", run: node("--test", "scripts/secrets.check.ts") },
  ],
};

/** Runs every step, also after a failed one, and returns the names of those that failed. */
export async function runSteps(steps: Step[]): Promise<string[]> {
  const failed: string[] = [];
  for (const { name, run: check, needs } of steps) {
    if (needs && failed.includes(needs)) {
      console.log(`\n--- ${name}: left out, because this failed: ${needs}`);
      continue;
    }
    console.log(`\n--- ${name}`);
    try {
      await check();
    } catch (error) {
      if (isStopping()) throw error;
      console.error((error as Error).message);
      failed.push(name);
    }
  }
  return failed;
}

/** Runs a program without showing what it prints, and returns that instead. */
export async function capture(
  command: string,
  args: string[],
): Promise<{ code: number | null; output: string }> {
  // One file for both streams keeps their order. A pipe could stay open after the program's end.
  const folder = mkdtempSync(join(tmpdir(), "lights-out-verify-"));
  const path = join(folder, "output.txt");
  const file = openSync(path, "w");
  try {
    const program = startProgram(command, args, {
      cwd: root,
      env: process.env,
      stdio: ["ignore", file, file],
      grace: grace + 10_000,
    });
    const code = await program.ended;
    return { code, output: readFileSync(path, "utf8") };
  } finally {
    closeSync(file);
    rmSync(folder, { recursive: true, force: true });
  }
}

export function summarize(results: Result[]): string {
  const lines = results.map(
    ({ name, passed, seconds }) =>
      `${passed ? "passed" : "FAILED"}  ${name} (${Math.round(seconds)} s)`,
  );
  const failed = results.filter(({ passed }) => !passed);
  const end =
    failed.length === 0
      ? ["All checks passed."]
      : ["Run a failed part alone:", ...failed.map(({ name }) => `  vp run verify:${name}`)];
  return [...lines, "", ...end].join("\n");
}

async function runEverything(): Promise<void> {
  const results: Result[] = [];

  // Each part is a program of its own. What it prints is shown at its end, in one piece.
  const part = async (name: string) => {
    console.log(`${name} has started.`);
    const start = performance.now();
    const { code, output } = await capture(process.execPath, [import.meta.filename, name]);
    if (isStopping()) throw new Error("Stopped.");
    console.log(`\n========== ${name} ==========\n${output}`);
    results.push({ name, passed: code === 0, seconds: (performance.now() - start) / 1000 });
  };

  // `generated` runs before every part that uses its files. It writes them again and puts them back,
  // while `web` reads them. Each build of the API may update its description, so after `api` an
  // outdated one would not be found.
  // No two parts at the same time use the same build folder: `generated` builds both apps, `web` the
  // web app, `api` the API, and `browser` builds both and runs from those folders.
  // `browser` and `tooling` keep the whole computer busy, and their tests have time limits, so each
  // runs alone. Inside `tooling`, the tests tagged "@alone" run after all others.
  await Promise.all([
    part("generated").then(() => Promise.all([part("web"), part("api")])),
    part("secrets"),
  ]);
  await part("browser");
  await part("tooling");

  console.log(`\n${summarize(results)}`);
  if (results.some(({ passed }) => !passed)) process.exitCode = 1;
}

if (import.meta.main) {
  await runCommand(async () => {
    const [name, ...args] = process.argv.slice(2);
    if (!name) return runEverything();
    const steps = parts[name];
    if (!steps) throw new Error(`Unknown part. Choose one of: ${Object.keys(parts).join(", ")}`);
    const failed = await runSteps(steps(args));
    if (failed.length > 0) throw new Error(`\nFailed: ${failed.join(", ")}`);
  });
}
