// Runs the steps of one job of a GitHub workflow as a runner would for a pull request, as far as
// needed to see which of its checks would run. The repository and the pull request are made for the
// test. The steps that decide are run. Those that install and check are only noted, and actions are
// not run at all, except that the checkout is done with the depth that the job asks for.
import { execFileSync, spawnSync } from "node:child_process";
import {
  chmodSync,
  cpSync,
  mkdirSync,
  mkdtempSync,
  readFileSync,
  rmSync,
  writeFileSync,
} from "node:fs";
import { tmpdir } from "node:os";
import { delimiter, dirname, join } from "node:path";
import { cleanEnvironment, repositoryRoot } from "./commands.ts";

interface Step {
  id?: string;
  run?: string;
  uses?: string;
  if?: string | boolean;
  shell?: string;
  env?: Record<string, unknown>;
  with?: Record<string, unknown>;
}

export interface RunnableJob {
  env?: Record<string, unknown>;
  steps?: Step[];
}

/** What the branch of a pull request changes, one entry for each commit. */
export type Change = ({ write: string } | { remove: string } | { move: string; to: string })[];

export interface PullRequest {
  /** The branch that it goes into. */
  base: "develop" | "main";
  commits: Change[];
  /** What is wrong with git while the job runs. */
  brokenGit?: "every command" | "every comparison";
}

/** A step that installs or checks. It takes long, so it is not run here. */
const work = /\bscripts\/setup\.ts\b|\bvp run\b/;

const repository = "lights-out-owner/lights-out";

// ---------------------------------------------------------------------------------------------
// The expressions of GitHub, as far as a condition of these jobs can need them

type Context = Record<string, unknown>;

function evaluate(expression: string, context: Context, failed: boolean): unknown {
  const lookUp = (path: string) =>
    path
      .split(".")
      .reduce<unknown>((value, key) => (value as Context | undefined)?.[key], context) ?? "";
  const functions: Record<string, (...args: string[]) => unknown> = {
    success: () => !failed,
    failure: () => failed,
    always: () => true,
    cancelled: () => false,
    contains: (all, one) => String(all).toLowerCase().includes(String(one).toLowerCase()),
    startsWith: (all, one) => String(all).toLowerCase().startsWith(String(one).toLowerCase()),
    endsWith: (all, one) => String(all).toLowerCase().endsWith(String(one).toLowerCase()),
    fromJSON: (text) => JSON.parse(text),
  };
  const code = expression.replace(
    /'(?:[^']|'')*'|==|!=|\b[A-Za-z_][\w-]*(?:\.[A-Za-z_][\w-]*)*/g,
    (token, at: number) => {
      if (token.startsWith("'")) return JSON.stringify(token.slice(1, -1).replaceAll("''", "'"));
      if (token === "==") return "===";
      if (token === "!=") return "!==";
      if (["true", "false", "null"].includes(token)) return token;
      const called = /^\s*\(/.test(expression.slice(at + token.length));
      return called ? `functions.${token}` : `lookUp(${JSON.stringify(token)})`;
    },
  );
  return new Function("lookUp", "functions", `return (${code});`)(lookUp, functions);
}

const filled = (text: string, context: Context) =>
  text.replace(/\$\{\{(.*?)\}\}/gs, (_, expression: string) =>
    String(evaluate(expression, context, false)),
  );

const filledValues = (values: Record<string, unknown> | undefined, context: Context) =>
  Object.fromEntries(
    Object.entries(values ?? {}).map(([name, value]) => [name, filled(String(value), context)]),
  );

function runs(step: Step, context: Context, failed: boolean): boolean {
  if (step.if === undefined) return !failed;
  const condition = String(step.if)
    .trim()
    .replace(/^\$\{\{(.*)\}\}$/s, "$1");
  const value = Boolean(evaluate(condition, context, failed));
  // Without a function about the state of the job, GitHub adds `success()`.
  return /\b(success|failure|always|cancelled)\s*\(/.test(condition) ? value : !failed && value;
}

/** The lines `name=value` and `name<<END` of GITHUB_OUTPUT and GITHUB_ENV. */
function written(path: string): Record<string, string> {
  const values: Record<string, string> = {};
  const lines = readFileSync(path, "utf8").split("\n");
  for (let index = 0; index < lines.length; index++) {
    const many = lines[index].match(/^([^=]+?)<<(.+)$/);
    if (many) {
      const end = lines.indexOf(many[2], index + 1);
      values[many[1]] = lines.slice(index + 1, end).join("\n");
      index = end;
    } else if (lines[index].includes("=")) {
      const at = lines[index].indexOf("=");
      values[lines[index].slice(0, at)] = lines[index].slice(at + 1);
    }
  }
  return values;
}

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

/** The files that a change can remove or move, besides the scripts and workflows of this project. */
export const filesBefore = [
  "scripts/old.ts",
  "tests/e2e/support/old.ts",
  "apps/web/src/lib/old.ts",
];

function commitAll(folder: string, message: string): void {
  git(folder, "add", "--all");
  git(folder, "commit", "--quiet", "--allow-empty", "--message", message);
}

/**
 * The repository on GitHub, with the branches of the pull request, and its merge commit, which the
 * jobs check out.
 */
function makeOrigin(folder: string, { base, commits }: PullRequest) {
  mkdirSync(folder);
  git(folder, "init", "--quiet", "--initial-branch=develop");
  // A script that decides may be one of these.
  for (const part of ["scripts", ".github", "package.json"]) {
    cpSync(join(repositoryRoot, part), join(folder, part), { recursive: true });
  }
  for (const path of filesBefore) put(folder, path, content(path));
  commitAll(folder, "the project");
  git(folder, "branch", "main");
  const baseSha = git(folder, "rev-parse", "HEAD");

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
  const headSha = git(folder, "rev-parse", "HEAD");

  git(folder, "switch", "--quiet", "--detach", base);
  git(folder, "merge", "--quiet", "--no-ff", "--message", "merge", "feature");
  const mergeSha = git(folder, "rev-parse", "HEAD");
  git(folder, "update-ref", "refs/pull/1/merge", mergeSha);
  git(folder, "config", "uploadpack.allowAnySHA1InWant", "true");
  return { baseSha, headSha, mergeSha };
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
  { env: workflowEnv, matrix = {} }: { env?: Record<string, unknown>; matrix?: object } = {},
): JobRun {
  const temporary = mkdtempSync(join(tmpdir(), "lights-out-job-"));
  try {
    const origin = join(temporary, "origin");
    const folder = join(temporary, "work");
    const { baseSha, headSha, mergeSha } = makeOrigin(origin, pullRequest);
    const checkout = job.steps?.find((step) => step.uses?.startsWith("actions/checkout@"));
    checkOut(folder, origin, mergeSha, Number(checkout?.with?.["fetch-depth"] ?? 1));

    const event = {
      action: "synchronize",
      number: 1,
      pull_request: {
        number: 1,
        base: { ref: pullRequest.base, sha: baseSha, repo: { full_name: repository } },
        head: { ref: "feature", sha: headSha, repo: { full_name: repository } },
      },
      repository: { full_name: repository },
    };
    const eventPath = join(temporary, "event.json");
    writeFileSync(eventPath, JSON.stringify(event));

    const outputPath = join(temporary, "output");
    const envPath = join(temporary, "env");
    const runner = {
      CI: "true",
      GITHUB_ACTIONS: "true",
      GITHUB_EVENT_NAME: "pull_request",
      GITHUB_EVENT_PATH: eventPath,
      GITHUB_BASE_REF: pullRequest.base,
      GITHUB_HEAD_REF: "feature",
      GITHUB_REF: "refs/pull/1/merge",
      GITHUB_SHA: mergeSha,
      GITHUB_REPOSITORY: repository,
      GITHUB_WORKSPACE: folder,
      GITHUB_OUTPUT: outputPath,
      GITHUB_ENV: envPath,
      GITHUB_STEP_SUMMARY: join(temporary, "summary"),
      RUNNER_TEMP: temporary,
      RUNNER_OS: "Linux",
    };
    const github = {
      event_name: "pull_request",
      event,
      base_ref: pullRequest.base,
      head_ref: "feature",
      ref: "refs/pull/1/merge",
      sha: mergeSha,
      repository,
      workspace: folder,
    };
    const steps: Record<string, { outputs: object; outcome: string; conclusion: string }> = {};
    const jobEnv: Record<string, string> = {};
    const context: Context = { github, matrix, steps, runner: { os: "Linux", temp: temporary } };
    context.env = jobEnv;
    Object.assign(jobEnv, filledValues(workflowEnv, context), filledValues(job.env, context));

    const broken = join(temporary, "broken");
    if (pullRequest.brokenGit) breakGit(broken, pullRequest.brokenGit);

    const result: JobRun = { work: [], log: "" };
    let failed = false;
    for (const step of job.steps ?? []) {
      const stepEnv = { ...jobEnv, ...filledValues(step.env, { ...context, env: jobEnv }) };
      const here = { ...context, env: stepEnv };
      if (!runs(step, here, failed) || step.run === undefined) continue;
      const script = filled(step.run, here);
      if (work.test(script)) {
        result.work.push(script.trim());
        continue;
      }

      const file = join(temporary, "step.sh");
      writeFileSync(file, script);
      writeFileSync(outputPath, "");
      writeFileSync(envPath, "");
      const environment: NodeJS.ProcessEnv = { ...gitEnvironment(), ...runner, ...stepEnv };
      if (pullRequest.brokenGit) environment.PATH = `${broken}${delimiter}${environment.PATH}`;
      // The two ways in which GitHub runs bash, without and with `shell: bash`.
      const options = step.shell === "bash" ? ["--noprofile", "--norc", "-eo", "pipefail"] : ["-e"];
      const ended = spawnSync("bash", [...options, file], {
        cwd: folder,
        env: environment,
        encoding: "utf8",
        timeout: 60_000,
      });
      result.log += `${script}\n=> exit code ${ended.status}\n${ended.stdout}${ended.stderr}\n`;
      Object.assign(jobEnv, written(envPath));
      const outcome = ended.status === 0 ? "success" : "failure";
      if (step.id) steps[step.id] = { outputs: written(outputPath), outcome, conclusion: outcome };
      if (ended.status !== 0) failed = true;
    }
    return result;
  } finally {
    rmSync(temporary, { recursive: true, force: true });
  }
}
