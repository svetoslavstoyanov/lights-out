// Stop hook: runs the fast checks before a session may finish. When they fail, exit code 2 sends
// the end of their output to Claude, which then continues. It checks the checkout it lies in, the
// folder the session started in.
import { execFileSync } from "node:child_process";
import { createHash } from "node:crypto";
import {
  closeSync,
  existsSync,
  lstatSync,
  openSync,
  readFileSync,
  readlinkSync,
  writeFileSync,
} from "node:fs";
import { join } from "node:path";
import { json } from "node:stream/consumers";
import { stripVTControlCharacters } from "node:util";
import { isStopping, runCommand, startProgram } from "../../scripts/programs.ts";

const root = join(import.meta.dirname, "../..");

// Shorter than the `timeout` in .claude/settings.json. After that, Claude Code ends this hook and
// may leave it no time to end the checks.
const limit = 285_000;

/** How much of the failed check's output Claude gets, in characters. */
const shown = 5000;

interface StopInput {
  stop_hook_active?: boolean;
  background_tasks?: { type: string }[];
}

const git = (...args: string[]) =>
  execFileSync("git", args, { cwd: root, encoding: "utf8", stdio: ["ignore", "pipe", "ignore"] });

/** One value for the content of every file, committed or not, except those that Git ignores. */
function readFingerprint(): string {
  const paths = git("ls-files", "-z", "--cached", "--others", "--exclude-standard").split("\0");
  const hash = createHash("sha256");
  for (const path of [...new Set(paths)].filter(Boolean).toSorted()) {
    const file = join(root, path);
    const status = lstatSync(file, { throwIfNoEntry: false });
    // Git still lists a deleted file until the deletion is committed.
    if (!status || status.isDirectory()) continue;
    const content = status.isSymbolicLink() ? readlinkSync(file) : readFileSync(file);
    hash.update(`${path}\0${content.length}\0`).update(content);
  }
  return hash.digest("hex");
}

/** The part of the output that belongs to the failed check, shortened to its end. */
function showFailure(output: string): string {
  // `vp run` prints each command as "$ command". The first one that fails is the last one.
  const failed = output.slice(output.lastIndexOf("\n$ ") + 1).trim();
  if (failed.length <= shown) return failed;
  const command = failed.slice(0, failed.indexOf("\n"));
  const end = failed.slice(-shown);
  return `${command}\n...\n${end.slice(end.indexOf("\n") + 1)}`;
}

await runCommand(async () => {
  const input = (await json(process.stdin)) as StopInput;
  // Claude already continues because of this hook. Another stop could go on forever.
  if (input.stop_hook_active) return;
  // The work is not finished, and that agent uses the same folders.
  const agents = ["subagent", "teammate", "workflow"];
  if (input.background_tasks?.some(({ type }) => agents.includes(type))) return;

  // Git's own folder for this checkout. A worktree has one of its own.
  const memory = git("rev-parse", "--absolute-git-dir").trim();
  const passed = join(memory, "fast-checks.passed");
  // Taken before the checks, so a file that changes while they run counts as a change.
  const fingerprint = readFingerprint();
  if (existsSync(passed) && readFileSync(passed, "utf8") === fingerprint) return;

  const vp = join(root, "node_modules/vite-plus/bin/vp");
  if (!existsSync(vp)) {
    throw new Error("The fast checks did not run. Install everything first: node scripts/setup.ts");
  }

  // A file and no pipe, because a pipe could stay open after the program's end.
  const log = join(memory, "fast-checks.log");
  const file = openSync(log, "w");
  const program = startProgram(process.execPath, [vp, "run", "verify:fast"], {
    cwd: root,
    env: process.env,
    stdio: ["ignore", file, file],
    grace: 500,
  });
  let late = false;
  const timer = setTimeout(() => {
    late = true;
    void program.stop();
  }, limit);
  const code = await program.ended;
  clearTimeout(timer);
  closeSync(file);

  if (isStopping()) throw new Error("Stopped.");
  if (late) throw new Error("The fast checks took too long and were stopped: vp run verify:fast");
  if (code === 0) {
    writeFileSync(passed, fingerprint);
    return;
  }
  console.error(`The fast checks failed. They stop at the first problem, so after fixing it, run them again: vp run verify:fast
The whole output is in ${log}

${showFailure(stripVTControlCharacters(readFileSync(log, "utf8")))}`);
  process.exitCode = 2;
});
