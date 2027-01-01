// Runs the steps of one job of a GitHub workflow as a runner would for a pull request, as far as
// needed to see which of its checks would run. The repository and the pull request are made for the
// test. The steps that decide are run. Those that install and check are only noted, and actions are
// not run at all, except that the checkout is done with the depth that the job asks for. It knows
// only what the `tooling` job uses of GitHub, and fails on an expression that it does not know.
import { execFileSync, spawnSync } from "node:child_process";
import { chmodSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { delimiter, dirname, join } from "node:path";
import { cleanEnvironment } from "./commands.ts";

interface Step {
  id?: string;
  run?: string;
  uses?: string;
  if?: string;
  env?: Record<string, unknown>;
  with?: Record<string, unknown>;
}

export interface RunnableJob {
  steps?: Step[];
}

/** What the branch of a pull request changes, one entry for each commit. */
export type Change = ({ write: string } | { remove: string } | { move: string; to: string })[];

export interface PullRequest {
  /** The branch that it goes into. */
  base: "develop" | "main";
  commits: Change[];
  /**
   * Files that the base changed after the branch started. The branch then merged the base but kept
   * its own copies, so the pull request undoes these changes.
   */
  undone?: string[];
  /** What is wrong with git while the job runs. */
  brokenGit?: "every command" | "every comparison";
}

/** A step that installs or checks. It takes long, so it is not run here. */
const work = /\bscripts\/setup\.ts\b|\bvp run\b/;

/** The value of an expression of GitHub, which here may only be a name such as `matrix.part`. */
function lookUp(expression: string, context: object): string {
  const path = expression.trim();
  if (!/^[\w-]+(\.[\w-]+)+$/.test(path)) throw new Error(`Not known to this test: ${path}`);
  const value = path
    .split(".")
    .reduce<unknown>((at, key) => (at as Record<string, unknown> | undefined)?.[key], context);
  return String(value ?? "");
}

const filled = (text: string, context: object) =>
  text.replace(/\$\{\{(.*?)\}\}/gs, (_, expression: string) => lookUp(expression, context));

/** The lines `name=value` of GITHUB_OUTPUT. */
const written = (path: string): Record<string, string> =>
  Object.fromEntries(
    readFileSync(path, "utf8")
      .split("\n")
      .filter((line) => line.includes("="))
      .map((line) => [line.slice(0, line.indexOf("=")), line.slice(line.indexOf("=") + 1)]),
  );

// ---------------------------------------------------------------------------------------------
// The repository

// Without the settings of the computer, such as signing or hooks.
const gitEnvironment = () =>
  cleanEnvironment({
    GIT_CONFIG_GLOBAL: "/dev/null",
    GIT_CONFIG_NOSYSTEM: "1",
    GIT_AUTHOR_NAME: "Test",
    GIT_AUTHOR_EMAIL: "test@test.example",
    GIT_COMMITTER_NAME: "Test",
    GIT_COMMITTER_EMAIL: "test@test.example",
  });

const git = (folder: string, ...args: string[]) =>
  execFileSync("git", args, { cwd: folder, env: gitEnvironment(), encoding: "utf8" }).trim();

function put(folder: string, path: string, text: string): void {
  mkdirSync(dirname(join(folder, path)), { recursive: true });
  writeFileSync(join(folder, path), text);
}

const content = (path: string) => `The content of ${path}\n`.repeat(20);

/** The files that a change can remove or move. */
const filesBefore = ["scripts/old.ts", "tests/e2e/support/old.ts", "apps/web/src/lib/old.ts"];

function commitAll(folder: string, message: string): void {
  git(folder, "add", "--all");
  git(folder, "commit", "--quiet", "--allow-empty", "--message", message);
}

/**
 * The repository on GitHub, with the branches of the pull request, and its merge commit, which the
 * jobs check out.
 */
function makeOrigin(folder: string, { base, commits, undone }: PullRequest) {
  mkdirSync(folder);
  git(folder, "init", "--quiet", "--initial-branch=develop");
  for (const path of filesBefore) put(folder, path, content(path));
  commitAll(folder, "the project");
  git(folder, "branch", "main");

  git(folder, "switch", "--quiet", "--create", "feature");
  for (const [number, change] of commits.entries()) {
    for (const one of change) {
      if ("write" in one) put(folder, one.write, content(`${one.write}, commit ${number}`));
      else if ("remove" in one) rmSync(join(folder, one.remove));
      else {
        mkdirSync(dirname(join(folder, one.to)), { recursive: true });
        git(folder, "mv", one.move, one.to);
      }
    }
    commitAll(folder, `change ${number}`);
  }

  if (undone) {
    git(folder, "switch", "--quiet", base);
    for (const path of undone) put(folder, path, content(`${path}, changed on ${base}`));
    commitAll(folder, "change on the base");
    git(folder, "switch", "--quiet", "feature");
    git(folder, "merge", "--quiet", "--strategy=ours", "--message", "keep own files", base);
  }

  git(folder, "switch", "--quiet", "--detach", base);
  git(folder, "merge", "--quiet", "--no-ff", "--message", "merge", "feature");
  const mergeSha = git(folder, "rev-parse", "HEAD");
  git(folder, "config", "uploadpack.allowAnySHA1InWant", "true");
  return mergeSha;
}

/** As actions/checkout does for a pull request. A depth of 0 brings the whole history. */
function checkOut(folder: string, origin: string, mergeSha: string, depth: number): void {
  mkdirSync(folder);
  git(folder, "init", "--quiet");
  git(folder, "remote", "add", "origin", `file://${origin}`);
  const merge = `+${mergeSha}:refs/remotes/pull/1/merge`;
  const wanted =
    depth === 0 ? ["+refs/heads/*:refs/remotes/origin/*", merge] : [`--depth=${depth}`, merge];
  git(folder, "fetch", "--quiet", "--no-tags", "origin", ...wanted);
  git(folder, "checkout", "--quiet", "--detach", mergeSha);
}

/** A `git` that fails, for every command or only for those that compare commits. */
function breakGit(folder: string, what: NonNullable<PullRequest["brokenGit"]>): void {
  const real = execFileSync("sh", ["-c", "command -v git"], { encoding: "utf8" }).trim();
  const comparisons = "diff|diff-tree|diff-index|log|show|whatchanged|merge-base|rev-list";
  const script =
    what === "every command"
      ? `#!/bin/sh\necho "git is broken" >&2\nexit 128\n`
      : `#!/bin/sh
for argument in "$@"; do
  case "$argument" in
    ${comparisons}) echo "git $argument is broken" >&2; exit 128 ;;
  esac
done
exec ${real} "$@"
`;
  put(folder, "git", script);
  chmodSync(join(folder, "git"), 0o755);
}

// ---------------------------------------------------------------------------------------------
// The job

export interface JobRun {
  /** The scripts of the steps that install or check and would run, with their values filled in. */
  work: string[];
  /** What the other steps printed, for the message of a failed test. */
  log: string;
}

export function runJob(
  job: RunnableJob,
  pullRequest: PullRequest,
  { matrix }: { matrix: object },
): JobRun {
  const temporary = mkdtempSync(join(tmpdir(), "lights-out-job-"));
  try {
    const origin = join(temporary, "origin");
    const folder = join(temporary, "work");
    const mergeSha = makeOrigin(origin, pullRequest);
    const checkout = job.steps?.find((step) => step.uses?.startsWith("actions/checkout@"));
    checkOut(folder, origin, mergeSha, Number(checkout?.with?.["fetch-depth"] ?? 1));

    const outputPath = join(temporary, "output");
    const steps: Record<string, { outputs: Record<string, string> }> = {};
    const context = { github: { base_ref: pullRequest.base }, matrix, steps };

    const broken = join(temporary, "broken");
    if (pullRequest.brokenGit) breakGit(broken, pullRequest.brokenGit);

    const result: JobRun = { work: [], log: "" };
    // Actions are not run.
    for (const step of job.steps ?? []) {
      if (step.run === undefined) continue;
      if (step.if !== undefined && !lookUp(step.if, context)) continue;
      const script = filled(step.run, context);
      if (work.test(script)) {
        result.work.push(script.trim());
        continue;
      }

      const file = join(temporary, "step.sh");
      writeFileSync(file, script);
      writeFileSync(outputPath, "");
      const env: NodeJS.ProcessEnv = { ...gitEnvironment(), GITHUB_OUTPUT: outputPath };
      for (const [name, value] of Object.entries(step.env ?? {})) {
        env[name] = filled(String(value), context);
      }
      if (pullRequest.brokenGit) env.PATH = `${broken}${delimiter}${env.PATH}`;
      // As GitHub runs bash for a step that names no shell.
      const ended = spawnSync("bash", ["-e", file], {
        cwd: folder,
        env,
        encoding: "utf8",
        timeout: 60_000,
      });
      result.log += `${script}\n=> exit code ${ended.status}\n${ended.stdout}${ended.stderr}\n`;
      if (step.id) steps[step.id] = { outputs: written(outputPath) };
      // A failed step ends the job.
      if (ended.status !== 0) break;
    }
    return result;
  } finally {
    rmSync(temporary, { recursive: true, force: true });
  }
}
