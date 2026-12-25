// The hooks of Claude Code in .claude/hooks, in a small repository with a stand-in for `vp`. The
// acceptance tests run them with the real tools: tests/e2e/tooling/us5-hooks.spec.ts.
import { execFileSync, spawn } from "node:child_process";
import {
  cpSync,
  existsSync,
  mkdirSync,
  mkdtempSync,
  readFileSync,
  realpathSync,
  rmSync,
  writeFileSync,
} from "node:fs";
import { tmpdir } from "node:os";
import { dirname, join } from "node:path";
import { text } from "node:stream/consumers";
import { afterEach, beforeEach, expect, it } from "vite-plus/test";
import { root } from "./settings.ts";

const vp = "node_modules/vite-plus/bin/vp";
const hooks = [".claude/hooks/format-file.ts", ".claude/hooks/fast-checks.ts"];
const scripts = ["scripts/generate.ts", "scripts/programs.ts", "scripts/settings.ts"];

let folder: string;
let main: string;
let worktree: string;

const git = (...args: string[]) =>
  execFileSync("git", ["-c", "user.name=a", "-c", "user.email=a@localhost", ...args], {
    cwd: main,
    stdio: "pipe",
  });
const read = (path: string) => readFileSync(path, "utf8");
function write(path: string, content: string): void {
  mkdirSync(dirname(path), { recursive: true });
  writeFileSync(path, content);
}
/** Replaces `vp` in a checkout. It gets `run`, a counter, and the checkout as its folder. */
const installVp = (checkout: string, code: string) =>
  write(
    join(checkout, vp),
    `const { appendFileSync, writeFileSync } = require("node:fs");
    const { spawn } = require("node:child_process");
    appendFileSync("node_modules/runs", "x");
    ${code}`,
  );
const runs = (checkout: string) => {
  const file = join(checkout, "node_modules/runs");
  return existsSync(file) ? read(file).length : 0;
};

function startHook(checkout: string, hook: string, input: object) {
  const child = spawn(process.execPath, [join(checkout, ".claude/hooks", hook)], {
    cwd: folder,
    stdio: ["pipe", "pipe", "pipe"],
  });
  child.stdin.end(JSON.stringify(input));
  const ended = Promise.all([
    new Promise<number | null>((done) => child.once("exit", done)),
    text(child.stdout),
    text(child.stderr),
  ]).then(([code, output, errors]) => ({ code, output, errors }));
  return { child, ended };
}
const formatFile = (checkout: string, file: string) =>
  startHook(checkout, "format-file.ts", { tool_input: { file_path: file } }).ended;
const fastChecks = (checkout = main, types: string[] = []) =>
  startHook(checkout, "fast-checks.ts", { background_tasks: types.map((type) => ({ type })) })
    .ended;

const isRunning = (pid: number) => {
  try {
    process.kill(pid, 0);
    return true;
  } catch {
    return false;
  }
};

beforeEach(() => {
  folder = realpathSync.native(mkdtempSync(join(tmpdir(), "lights-out-hooks-")));
  main = join(folder, "main");
  worktree = join(main, ".claude/worktrees/agent");
  for (const path of [...hooks, ...scripts]) {
    if (existsSync(join(root, path))) cpSync(join(root, path), join(main, path));
  }
  write(join(main, "scripts/database.ts"), "");
  write(join(main, "package.json"), '{ "type": "module" }');
  write(join(main, ".gitignore"), "node_modules/\n.claude/worktrees/\n");
  write(join(main, "a.ts"), "a\n");
  git("init", "--quiet");
  git("config", "core.autocrlf", "false");
  git("add", "--all");
  git("commit", "--quiet", "--message", "one");
  git("worktree", "add", "--quiet", "--detach", worktree);
  // CommonJS, like the stand-in.
  for (const checkout of [main, worktree]) write(join(checkout, "node_modules/package.json"), "{}");
});
afterEach(() => rmSync(folder, { recursive: true, force: true, maxRetries: 5 }));

it("formats a file of an agent's worktree with the tools of that worktree", async () => {
  installVp(main, 'writeFileSync(process.argv.at(-1), "main");');
  installVp(worktree, 'writeFileSync(process.argv.at(-1), "worktree");');

  const run = await formatFile(main, join(worktree, "a.ts"));

  expect(run).toEqual({ code: 0, output: "", errors: "" });
  expect(read(join(worktree, "a.ts"))).toBe("worktree");
});

it("leaves a file as it is, without a word, when its checkout is not installed yet", async () => {
  installVp(main, 'writeFileSync(process.argv.at(-1), "main");');

  const run = await formatFile(main, join(worktree, "a.ts"));

  expect(run).toEqual({ code: 0, output: "", errors: "" });
  expect(read(join(worktree, "a.ts"))).toBe("a\n");
});

it("runs the fast checks again after a change, but not after a commit of what passed", async () => {
  installVp(main, "");
  write(join(main, "b.ts"), "b\n");
  expect(await fastChecks()).toEqual({ code: 0, output: "", errors: "" });

  git("add", "--all");
  git("commit", "--quiet", "--message", "two");
  expect((await fastChecks()).code).toBe(0);
  expect(runs(main)).toBe(1);

  rmSync(join(main, "b.ts"));
  expect((await fastChecks()).code).toBe(0);
  expect(runs(main)).toBe(2);
});

it("does not take the passed checks of one checkout for another", async () => {
  installVp(main, "");
  installVp(worktree, "");

  await fastChecks(main);
  await fastChecks(worktree);

  expect([runs(main), runs(worktree)]).toEqual([1, 1]);
});

it("does not remember a pass when a file changed during the checks", async () => {
  installVp(main, 'writeFileSync("a.ts", "changed\\n");');

  await fastChecks();
  await fastChecks();

  expect(runs(main)).toBe(2);
});

it("leaves the fast checks out while another agent of the session works", async () => {
  installVp(main, "process.exit(1);");

  for (const type of ["subagent", "teammate", "workflow"]) {
    expect((await fastChecks(main, ["shell", type])).code, type).toBe(0);
  }
  expect(runs(main)).toBe(0);
  expect((await fastChecks(main, ["shell", "monitor", "MCP task"])).code).toBe(2);
});

it("shows only the failed check, and of a long one the end", async () => {
  installVp(
    main,
    `console.log("$ vp check && vp run test:unit\\npassed before\\n$ vp test run");
    for (let line = 0; line < 5000; line++) console.log("line " + line);
    console.error("FAIL a.test.ts");
    process.exitCode = 1;`,
  );

  const { code, errors } = await fastChecks();

  expect(code).toBe(2);
  expect(errors).toContain("vp run verify:fast");
  expect(errors).toContain("$ vp test run\n");
  expect(errors).toContain("line 4999\nFAIL a.test.ts");
  expect(errors).not.toContain("passed before");
  expect(errors.length).toBeLessThan(6000);
});

it("says what to do when the checkout is not installed, without stopping the session", async () => {
  const { code, errors } = await fastChecks();

  expect(code).toBe(1);
  expect(errors).toContain("node scripts/setup.ts");
});

const endless = `const child = spawn(process.execPath, ["-e", "setInterval(() => {}, 1000)"]);
  process.on("SIGINT", () => {});
  child.once("spawn", () => writeFileSync("node_modules/ids", process.pid + " " + child.pid));
  setInterval(() => {}, 1000);`;
const readIds = () => read(join(main, "node_modules/ids")).split(" ").map(Number);

// Windows has no polite way to end another program.
it.skipIf(process.platform === "win32")("takes the checks with it when it is ended", async () => {
  installVp(main, endless);
  const { child, ended } = startHook(main, "fast-checks.ts", {});
  await expect
    .poll(() => existsSync(join(main, "node_modules/ids")), { timeout: 20_000 })
    .toBe(true);

  child.kill("SIGTERM");

  expect((await ended).code).not.toBe(0);
  for (const id of readIds()) await expect.poll(() => isRunning(id)).toBe(false);
});

it("ends the checks itself before Claude Code's time limit", async () => {
  installVp(main, endless);
  const hook = join(main, ".claude/hooks/fast-checks.ts");
  const code = read(hook);
  expect(code).toContain("limit = 285_000");
  write(hook, code.replace("limit = 285_000", "limit = 1500"));

  const run = await fastChecks();

  expect(run.code).toBe(1);
  expect(run.errors).toContain("too long");
  for (const id of readIds()) await expect.poll(() => isRunning(id)).toBe(false);
});
