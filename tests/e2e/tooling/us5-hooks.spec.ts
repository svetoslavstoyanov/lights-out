// The hooks of Claude Code (plan.md, "Claude Code"), run as Claude Code runs them: the program, the
// documented JSON on standard input (https://code.claude.com/docs/en/hooks) and CLAUDE_PROJECT_DIR.
// Always in a temporary clone or repository, never in this checkout.
import { execFileSync, spawnSync } from "node:child_process";
import { mkdtempSync, readFileSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { setTimeout as sleep } from "node:timers/promises";
import { expect } from "@playwright/test";
import type { TemporaryClone } from "../support/clone.ts";
import { cleanEnvironment, repositoryRoot, start } from "../support/commands.ts";
import { test } from "../support/prepared.ts";
import { andRestore, edit, git, write } from "../support/verify.ts";

/** A hook that runs no checks has to answer well before the fast checks could have ended. */
const quickSeconds = 15;

interface HookRun {
  /** Nothing when the hook had to be stopped. */
  code: number | null;
  errors: string;
  seconds: number;
}

async function hook(
  clone: TemporaryClone,
  name: "format-file" | "fast-checks",
  folder: string,
  input: Record<string, unknown>,
): Promise<HookRun> {
  const cwd = join(clone.path, folder);
  const common = {
    session_id: "0f6c7a52-2f0e-4c1e-9d55-7b0f3a1c9e10",
    transcript_path: join(clone.directory, "transcript.jsonl"),
    cwd,
    permission_mode: "default",
  };
  const began = performance.now();
  const program = start(cwd, "node", [join(clone.path, ".claude/hooks", `${name}.ts`)], {
    env: { ...clone.env, CLAUDE_PROJECT_DIR: clone.path },
    input: JSON.stringify({ ...common, ...input }),
  });
  const code = await Promise.race([
    program.ended,
    sleep(10 * 60_000, "too long" as const, { ref: false }),
  ]);
  if (code === "too long") await program.stop();
  return {
    code: code === "too long" ? null : code,
    errors: program.errors(),
    seconds: (performance.now() - began) / 1000,
  };
}

/** What Claude Code sends after its Edit or Write tool changed the file. */
function formatFile(clone: TemporaryClone, file: string, folder: string): Promise<HookRun> {
  return hook(clone, "format-file", folder, {
    hook_event_name: "PostToolUse",
    tool_name: "Edit",
    tool_input: { file_path: file, old_string: "a", new_string: "b", replace_all: false },
    tool_response: { filePath: file, success: true },
    tool_use_id: "toolu_01ABC123",
  });
}

/** What Claude Code sends when the main session wants to finish. */
function fastChecks(
  clone: TemporaryClone,
  { active = false, folder = "" }: { active?: boolean; folder?: string } = {},
): Promise<HookRun> {
  return hook(clone, "fast-checks", folder, {
    hook_event_name: "Stop",
    stop_hook_active: active,
    last_assistant_message: "The change is finished.",
    background_tasks: [],
    session_crons: [],
  });
}

function expectEnd({ code, errors }: HookRun, expected: number, when: string): void {
  expect(code, `exit code ${when}. Standard error ends:\n${errors.slice(-3000)}`).toBe(expected);
}

/** Ended with 0 without running the checks. */
function expectQuickEnd(run: HookRun, when: string): void {
  expectEnd(run, 0, when);
  expect(run.seconds, `seconds ${when}`).toBeLessThan(quickSeconds);
}

/** Ended with 2, and told Claude on standard error which file is wrong. */
function expectStopped(run: HookRun, file: string, when: string): void {
  expectEnd(run, 2, when);
  expect(run.errors, `standard error ${when}`).toContain(file);
}

const read = (clone: TemporaryClone, path: string) => readFileSync(join(clone.path, path), "utf8");

const status = async (clone: TemporaryClone) =>
  (await git(clone, clone.path, "status", "--porcelain", "--untracked-files=all"))
    .split("\n")
    .filter(Boolean)
    .toSorted();

// Ways to spoil the format of a committed file that its formatter undoes completely.
const messyTypeScript = (text: string) => text.replace(/ = /g, "    =    ").replace(/;$/gm, "");
// Not the indentation of wrapped lines, which `dotnet format` leaves as it finds it.
const messyCSharp = (text: string) =>
  text.replace(/\bpublic /g, "public     ").replace(/^\{$/gm, "      {");

const badTypeScript = "export    const answer   =    42\n";
const goodTypeScript = "export const answer = 42;\n";

test("US5 hooks: an edited TypeScript or C# file is formatted, and no other file changes", async ({
  prepared,
}) => {
  test.setTimeout(20 * 60_000);
  const untouched = "apps/web/src/lib/dates.ts";

  await andRestore(prepared, async () => {
    edit(prepared.path, untouched, messyTypeScript);
    const other = read(prepared, untouched);

    for (const [file, folder, mess] of [
      ["apps/web/src/lib/errors.ts", "apps/api", messyTypeScript],
      ["apps/api/src/LightsOut.Api/Data/AppDbContext.cs", "apps/web", messyCSharp],
    ] as const) {
      const original = read(prepared, file);
      edit(prepared.path, file, mess);

      const run = await formatFile(prepared, join(prepared.path, file), folder);

      expectEnd(run, 0, `for ${file}`);
      expect(read(prepared, file), file).toBe(original);
    }
    expect(read(prepared, untouched), `${untouched}, which was not edited`).toBe(other);
    expect(await status(prepared), "changed files").toEqual([` M ${untouched}`]);
  });
});

// The fast checks take half a minute or more when they pass, so they pass only once. A format
// problem fails them within seconds. scripts/claude-hooks.test.ts has the rules of when they run.
test("US5 hooks: failing fast checks stop the session from finishing without an endless loop, and run again after a change", async ({
  prepared,
}) => {
  test.setTimeout(20 * 60_000);
  await andRestore(prepared, async () => {
    const note = "apps/web/src/lib/qa-note.ts";

    write(prepared.path, note, badTypeScript);
    expectStopped(
      await fastChecks(prepared, { folder: "apps/web" }),
      "qa-note.ts",
      "with a badly formatted file",
    );
    // The checks would still fail, so an exit code of 0 shows that they did not run.
    expectQuickEnd(await fastChecks(prepared, { active: true }), "with stop_hook_active");

    write(prepared.path, note, goodTypeScript);
    expectEnd(await fastChecks(prepared, { folder: "apps/api" }), 0, "after the problem was fixed");
    expectQuickEnd(await fastChecks(prepared), "when nothing changed since they passed");

    write(prepared.path, note, badTypeScript);
    expectStopped(await fastChecks(prepared), "qa-note.ts", "after another edit of a changed file");
    rmSync(join(prepared.path, note));
  });
});

/** Runs the commit hook as Claude Code does before a Bash command, and returns its exit code. */
function commitHook(folder: string, command: string): number | null {
  const script = join(repositoryRoot, ".claude/hooks/block-commit-on-main.sh");
  return spawnSync("bash", [script], {
    cwd: folder,
    env: cleanEnvironment(),
    input: JSON.stringify({
      hook_event_name: "PreToolUse",
      tool_name: "Bash",
      tool_input: { command },
      cwd: folder,
    }),
    timeout: 30_000,
  }).status;
}

test("US5 hooks: a commit on develop or main is refused, and on a feature branch it is not", () => {
  test.skip(process.platform === "win32", "the hook is a shell script");
  const folder = mkdtempSync(join(tmpdir(), "lights-out-test-"));
  const run = (...args: string[]) =>
    execFileSync("git", args, { cwd: folder, env: cleanEnvironment(), stdio: "pipe" });
  try {
    run("init", "--quiet", "--initial-branch=develop");
    run(
      "-c",
      "user.name=Test",
      "-c",
      "user.email=test@localhost",
      "-c",
      "commit.gpgsign=false",
      "commit",
      "--quiet",
      "--allow-empty",
      "--no-verify",
      "--message",
      "first",
    );

    for (const branch of ["develop", "main"]) {
      run("checkout", "--quiet", "-B", branch);
      expect(commitHook(folder, 'git commit -m "x"'), `on ${branch}`).toBe(2);
      expect(commitHook(tmpdir(), `git -C ${folder} commit -m x`), `-C, on ${branch}`).toBe(2);
    }
    run("checkout", "--quiet", "-b", "001-feature");
    expect(commitHook(folder, 'git commit -m "x"'), "on a feature branch").toBe(0);
  } finally {
    rmSync(folder, { recursive: true, force: true });
  }
});

interface HookSettings {
  matcher?: string;
  hooks: { type: string; command?: string; args?: string[]; timeout?: number; async?: boolean }[];
}

interface Settings {
  permissions: { deny: string[]; ask: string[] };
  hooks: Partial<Record<"PreToolUse" | "PostToolUse" | "Stop", HookSettings[]>>;
}

const settings = () =>
  JSON.parse(readFileSync(join(repositoryRoot, ".claude/settings.json"), "utf8")) as Settings;

/** Whether a matcher selects a tool, as the documentation of hooks describes it. */
function selects(matcher: string | undefined, tool: string): boolean {
  if (!matcher || matcher === "*") return true;
  if (/^[\w\- ,|]+$/.test(matcher)) return matcher.split(/[|,]/).some((one) => one.trim() === tool);
  return new RegExp(matcher).test(tool);
}

/** The entries of an event that run the script with Node, from any working folder. */
function registered(event: "PostToolUse" | "Stop", script: string) {
  return (settings().hooks[event] ?? []).flatMap(({ matcher, hooks }) =>
    hooks
      .filter((one) => {
        const command = [one.command, ...(one.args ?? [])].join(" ");
        return (
          one.type === "command" &&
          /\bnode\b/.test(command) &&
          command.includes("CLAUDE_PROJECT_DIR") &&
          command.includes(`.claude/hooks/${script}`)
        );
      })
      .map((one) => ({ ...one, matcher })),
  );
}

test("US5 hooks: the settings run each hook, and deny edits of the generated API client", () => {
  const format = registered("PostToolUse", "format-file.ts");
  expect(format.length, "PostToolUse hooks that run format-file.ts").toBe(1);
  for (const tool of ["Edit", "Write"]) expect(selects(format[0].matcher, tool), tool).toBe(true);

  const stop = registered("Stop", "fast-checks.ts");
  expect(stop.length, "Stop hooks that run fast-checks.ts").toBe(1);
  // Claude Code's own limit is 600 seconds. The checks take up to 95 here, more on a slow computer.
  expect(stop[0].timeout ?? 600, "timeout in seconds").toBeGreaterThanOrEqual(300);
  expect(stop[0].async ?? false, "a hook in the background cannot stop anything").toBe(false);

  const rule = /^Edit\((\/|\.\/|\*\*\/)?packages\/api-client\/src\/generated\/\*\*\)$/;
  expect(settings().permissions.deny).toContainEqual(expect.stringMatching(rule));
});

test("US5 hooks: the settings keep every earlier rule and the hook that blocks commits", () => {
  const { permissions, hooks } = settings();

  expect(permissions.deny).toEqual(
    expect.arrayContaining([
      "Read(**/.env.local)",
      "Read(**/.env.*.local)",
      "Bash(gh pr merge *)",
      "Bash(git push * main)",
      "Bash(git push * HEAD:main)",
      "Bash(git push * main:main)",
      "Bash(git push * develop)",
      "Bash(git push * HEAD:develop)",
      "Bash(git push * develop:develop)",
    ]),
  );
  expect(permissions.ask).toEqual(
    expect.arrayContaining([
      "Edit(.specify/memory/constitution.md)",
      "Edit(.claude/settings.json)",
      "Edit(.claude/settings.local.json)",
      "Edit(.claude/hooks/**)",
      "Edit(.claude/agents/**)",
      "Edit(.mcp.json)",
      "Read(**/.env)",
      "Edit(**/.env)",
      "Edit(**/.env.local)",
      "Edit(**/.env.*.local)",
      "Bash(docker compose down -v*)",
      "Bash(docker compose down *-v*)",
      "Bash(docker compose down *--volumes*)",
      "Bash(docker-compose down -v*)",
      "Bash(docker-compose down *-v*)",
      "Bash(docker-compose down *--volumes*)",
      "Bash(docker volume rm *)",
      "Bash(docker volume prune*)",
      "Bash(docker system prune*)",
      "Bash(dotnet ef database drop*)",
      "Bash(dropdb *)",
      "Bash(git merge *)",
      "Bash(git push --force *)",
      "Bash(git push -f *)",
      "Bash(git push * --force*)",
      "Bash(rm *)",
      "Bash(rmdir *)",
      "Bash(unlink *)",
      "Bash(shred *)",
      "Bash(git rm *)",
      "Bash(git clean *)",
      "Bash(find * -delete*)",
      "Bash(find * -exec rm *)",
    ]),
  );
  const commitBlock = (hooks.PreToolUse ?? []).filter(
    ({ matcher, hooks: entries }) =>
      selects(matcher, "Bash") &&
      entries.some(({ command }) => command?.includes(".claude/hooks/block-commit-on-main.sh")),
  );
  expect(commitBlock.length, "the hook that blocks commits on develop and main").toBe(1);
});
