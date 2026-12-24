// The two hooks of Claude Code (plan.md, "Claude Code"), run as Claude Code runs them: Node, the
// documented JSON on standard input (https://code.claude.com/docs/en/hooks) and CLAUDE_PROJECT_DIR.
// Always in a temporary clone, never in this checkout.
import { existsSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { setTimeout as sleep } from "node:timers/promises";
import { expect } from "@playwright/test";
import type { TemporaryClone } from "../support/clone.ts";
import { repositoryRoot, start } from "../support/commands.ts";
import { test } from "../support/prepared.ts";
import { andRestore, commit, edit, git, write } from "../support/verify.ts";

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
function formatFile(
  clone: TemporaryClone,
  file: string,
  { tool = "Edit", folder = "" }: { tool?: "Edit" | "Write"; folder?: string } = {},
): Promise<HookRun> {
  const change =
    tool === "Edit"
      ? { old_string: "a", new_string: "b", replace_all: false }
      : { content: existsSync(file) ? readFileSync(file, "utf8") : "" };
  return hook(clone, "format-file", folder, {
    hook_event_name: "PostToolUse",
    tool_name: tool,
    tool_input: { file_path: file, ...change },
    tool_response: { filePath: file, success: true },
    tool_use_id: "toolu_01ABC123",
  });
}

interface BackgroundTask {
  type: "shell" | "subagent";
  [field: string]: string;
}

const shellTask: BackgroundTask = {
  id: "task-001",
  type: "shell",
  status: "running",
  description: "the app",
  command: "vp run start",
};
const subagentTask: BackgroundTask = {
  id: "task-002",
  type: "subagent",
  status: "running",
  description: "a task of the developer",
  agent_type: "developer",
};

/** What Claude Code sends when the main session wants to finish. */
function fastChecks(
  clone: TemporaryClone,
  {
    active = false,
    tasks = [],
    folder = "",
  }: { active?: boolean; tasks?: BackgroundTask[]; folder?: string } = {},
): Promise<HookRun> {
  return hook(clone, "fast-checks", folder, {
    hook_event_name: "Stop",
    stop_hook_active: active,
    last_assistant_message: "The change is finished.",
    background_tasks: tasks,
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
const messySvelte = (text: string) =>
  text.replace(/^import (.*);$/gm, "import     $1").replace(/^(\s*(?:let|const) .*?) = /gm, "$1=");

const badTypeScript = "export    const answer   =    42\n";
const goodTypeScript = "export const answer = 42;\n";

test.beforeEach(() => test.setTimeout(20 * 60_000));

const formatted = [
  {
    kind: "TypeScript",
    file: "apps/web/src/lib/errors.ts",
    other: "apps/web/src/lib/dates.ts",
    folder: "apps/api",
    mess: messyTypeScript,
  },
  {
    kind: "Svelte",
    file: "apps/web/src/routes/+page.svelte",
    other: "apps/web/src/lib/dates.ts",
    folder: "apps/web/src",
    mess: messySvelte,
  },
  {
    kind: "C#",
    file: "apps/api/src/LightsOut.Api/Status/StatusReport.cs",
    other: "apps/api/src/LightsOut.Api/Status/DatabaseCheck.cs",
    folder: "apps/web",
    mess: messyCSharp,
  },
];

for (const { kind, file, other, folder, mess } of formatted) {
  test(`US5 hooks: an edited ${kind} file is formatted, and no other file changes`, async ({
    prepared,
  }) => {
    await andRestore(prepared, async () => {
      const original = read(prepared, file);
      edit(prepared.path, file, mess);
      edit(prepared.path, other, other.endsWith(".cs") ? messyCSharp : messyTypeScript);
      const untouched = read(prepared, other);

      expectEnd(
        await formatFile(prepared, join(prepared.path, file), { folder }),
        0,
        `for ${file}`,
      );

      expect(read(prepared, file), file).toBe(original);
      expect(read(prepared, other), `${other}, which was not edited`).toBe(untouched);
      expect(await status(prepared), "changed files").toEqual([` M ${other}`]);
    });
  });
}

test("US5 hooks: a new file written with a space in its name is formatted", async ({
  prepared,
}) => {
  await andRestore(prepared, async () => {
    const file = "apps/web/src/lib/two words.ts";
    write(prepared.path, file, badTypeScript);

    const run = await formatFile(prepared, join(prepared.path, file), { tool: "Write" });

    expectEnd(run, 0, `for ${file}`);
    expect(read(prepared, file), file).toBe(goodTypeScript);
    expect((await status(prepared)).length, "changed files").toBe(1);
  });
});

test("US5 hooks: generated, ignored and unknown files and files outside the project stay as they are", async ({
  prepared,
}) => {
  await andRestore(prepared, async () => {
    const api = "apps/api/src/LightsOut.Api";
    const generated: [string, (text: string) => string][] = [
      ["packages/api-client/src/generated/types.gen.ts", messyTypeScript],
      ["packages/tokens/tokens.css", (text) => text.replace(/^ +/gm, "").replace(/: /g, ":")],
      ["apps/web/messages/en-XA.json", (text) => text.replace(/": "/g, '"    :"')],
      ["apps/api/openapi/v1.json", (text) => text.replace(/": /g, '"    :')],
      [`${api}/Data/Migrations/20261224102414_Initial.Designer.cs`, messyCSharp],
    ];
    const messyClass = "public     class QaIgnored{ public int Id{get;set;} }\n";
    // Ignored by Git, so `andRestore` does not remove them.
    const ignored = {
      "apps/web/coverage/qa-ignored.ts": badTypeScript,
      [`${api}/obj/QaIgnored.cs`]: messyClass,
    };
    const unknown = {
      "docs/qa-notes.md": "#   Notes\n*    one\n",
      "docs/qa-notes.xyz": badTypeScript,
    };
    const outside = [
      [join(prepared.directory, "qa-outside.ts"), badTypeScript],
      [join(prepared.directory, "qa-outside.cs"), messyClass],
    ];

    try {
      for (const [path, mess] of generated) edit(prepared.path, path, mess);
      for (const [path, text] of Object.entries({ ...ignored, ...unknown })) {
        write(prepared.path, path, text);
      }
      for (const [path, text] of outside) writeFileSync(path, text);
      const files = [
        ...[...generated.map(([path]) => path), ...Object.keys({ ...ignored, ...unknown })].map(
          (path) => join(prepared.path, path),
        ),
        ...outside.map(([path]) => path),
      ];
      const before = files.map((path) => readFileSync(path, "utf8"));
      const changed = await status(prepared);

      for (const [index, file] of files.entries()) {
        const run = await formatFile(prepared, file, { folder: "apps/web" });

        expect.soft(run.code, `exit code for ${file}:\n${run.errors.slice(-1000)}`).toBe(0);
        expect.soft(readFileSync(file, "utf8"), file).toBe(before[index]);
      }
      expect(await status(prepared), "changed files").toEqual(changed);
    } finally {
      for (const path of Object.keys(ignored)) rmSync(join(prepared.path, path), { force: true });
      for (const [path] of outside) rmSync(path, { force: true });
    }
  });
});

test("US5 hooks: a half written or deleted file never blocks the edit", async ({ prepared }) => {
  await andRestore(prepared, async () => {
    const broken = {
      "apps/web/src/lib/qa-broken.ts": "export const = {\n",
      "apps/web/src/lib/qa-broken.svelte": "<div>\n  <span>\n</div>\n{#if}\n",
      "apps/api/src/LightsOut.Api/Status/QaBroken.cs":
        "namespace LightsOut.Api.Status;\n\npublic class {\n    void (\n",
    };
    for (const [path, text] of Object.entries(broken)) write(prepared.path, path, text);
    const deleted = ["ts", "svelte", "cs"].map((type) => `apps/web/src/lib/qa-deleted.${type}`);

    for (const path of [...Object.keys(broken), ...deleted]) {
      const run = await formatFile(prepared, join(prepared.path, path), { tool: "Write" });

      expect.soft(run.code, `exit code for ${path}:\n${run.errors.slice(-1000)}`).toBe(0);
    }
    for (const path of deleted) expect(existsSync(join(prepared.path, path)), path).toBe(false);
  });
});

// The fast checks take half a minute or more when they pass, so one test passes them once. A format
// problem fails them within seconds, so each "it ran again" is shown with one.
test("US5 hooks: failing fast checks stop the session from finishing without an endless loop, and passing ones run again only after a change", async ({
  prepared,
}) => {
  await andRestore(prepared, async () => {
    const note = "apps/web/src/lib/qa-note.ts";
    const added = "apps/web/src/lib/qa-added.ts";
    const tracked = "apps/web/src/lib/dates.ts";

    // A real problem, in a session that works in a subfolder.
    write(prepared.path, note, badTypeScript);
    expectStopped(
      await fastChecks(prepared, { folder: "apps/web" }),
      "qa-note.ts",
      "with a badly formatted file",
    );
    // The checks would still fail, so an exit code of 0 shows that they did not run.
    expectQuickEnd(await fastChecks(prepared, { active: true }), "with stop_hook_active");
    expectQuickEnd(
      await fastChecks(prepared, { tasks: [shellTask, subagentTask] }),
      "while a subagent works",
    );
    expectStopped(
      await fastChecks(prepared, { tasks: [shellTask] }),
      "qa-note.ts",
      "with only a shell task, after a run that failed",
    );

    // Fixed, but not committed.
    write(prepared.path, note, goodTypeScript);
    const passing = await status(prepared);
    expectEnd(await fastChecks(prepared, { folder: "apps/api" }), 0, "after the problem was fixed");
    expect(await status(prepared), "git status after the checks passed").toEqual(passing);
    expectQuickEnd(await fastChecks(prepared), "when nothing changed since they passed");
    expect(await status(prepared), "git status after a run that was left out").toEqual(passing);

    // The same list of changed files in `git status`, but another content.
    write(prepared.path, note, badTypeScript);
    expectStopped(await fastChecks(prepared), "qa-note.ts", "after another edit of a changed file");

    write(prepared.path, note, goodTypeScript);
    write(prepared.path, added, badTypeScript);
    expectStopped(await fastChecks(prepared), "qa-added.ts", "after a new untracked file");
    rmSync(join(prepared.path, added));

    edit(prepared.path, tracked, messyTypeScript);
    expectStopped(await fastChecks(prepared), "dates.ts", "after an uncommitted change");
    await git(prepared, prepared.path, "checkout", "--quiet", "--", tracked);

    expectQuickEnd(await fastChecks(prepared), "when the changes since they passed are undone");

    edit(prepared.path, tracked, messyTypeScript);
    await commit(prepared, "a badly formatted file");
    expect(await status(prepared), "git status after the commit").toEqual([]);
    expectStopped(await fastChecks(prepared), "dates.ts", "after a committed change");
  });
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

test("US5 hooks: the settings format each file after it was edited or written", () => {
  const found = registered("PostToolUse", "format-file.ts");

  expect(found.length, "PostToolUse hooks that run format-file.ts").toBe(1);
  const [{ matcher }] = found;
  for (const tool of ["Edit", "Write"]) expect(selects(matcher, tool), tool).toBe(true);
  for (const tool of ["Read", "Bash"]) expect(selects(matcher, tool), tool).toBe(false);
});

test("US5 hooks: the settings run the fast checks before a session finishes, with enough time", () => {
  const found = registered("Stop", "fast-checks.ts");

  expect(found.length, "Stop hooks that run fast-checks.ts").toBe(1);
  // Claude Code's own limit is 600 seconds. The checks take up to 95 here, more on a slow computer.
  expect(found[0].timeout ?? 600, "timeout in seconds").toBeGreaterThanOrEqual(300);
  expect(found[0].async ?? false, "a hook in the background cannot stop anything").toBe(false);
});

test("US5 hooks: the settings deny edits of the generated API client", () => {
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
