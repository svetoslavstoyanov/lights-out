import { execFileSync, spawn, spawnSync } from "node:child_process";
import { delimiter, resolve, sep } from "node:path";
import { setTimeout as sleep } from "node:timers/promises";
import { stripVTControlCharacters } from "node:util";

export const repositoryRoot = resolve(import.meta.dirname, "../../..");

const windows = process.platform === "win32";

// Settings of this checkout would win over a clone's own. The last group is set by test runners,
// and Git's variables would send commands to the wrong repository.
const inherited =
  /^(PRODUCT_|SUPPORT_EMAIL$|POSTGRES_|INSTANCE_|ENABLE_TEST_LANGUAGE$|LIMIT_|TRUSTED_NETWORK$|COMPOSE_|ConnectionStrings__|API_INTERNAL_URL$|APP_VERSION$|(PORT|HOST|ORIGIN)$|TEST_WORKER_INDEX$|TEST_PARALLEL_INDEX$|FORCE_COLOR$|GIT_(DIR|WORK_TREE|INDEX_FILE|COMMON_DIR|OBJECT_DIRECTORY)$)|_PORT$/;

/** The environment for programs in a clone: nothing that belongs to this checkout. */
export function cleanEnvironment(extra: Record<string, string> = {}): NodeJS.ProcessEnv {
  const env = Object.fromEntries(
    Object.entries(process.env).filter(([name]) => !inherited.test(name)),
  );
  // Package runners put this checkout's own programs on the path.
  const path = Object.keys(env).find((name) => name.toUpperCase() === "PATH") ?? "PATH";
  env[path] = (env[path] ?? "")
    .split(delimiter)
    .filter((folder) => {
      const own = folder.startsWith(`${repositoryRoot}${sep}`);
      return !own || !folder.split(sep).includes("node_modules");
    })
    .join(delimiter);
  // Without this, .NET leaves idle build processes running after a test.
  return { ...env, NO_COLOR: "1", MSBUILDDISABLENODEREUSE: "1", ...extra };
}

export interface CommandOptions {
  env: NodeJS.ProcessEnv;
  /** Typed into the program, which then gets the end of its input. */
  input?: string;
}

export interface Program {
  /** Everything it printed so far, both streams, without colours. */
  output(): string;
  /** Only what it printed on standard error, without colours. */
  errors(): string;
  running(): boolean;
  /** Settles when the program has ended, with its exit code. */
  ended: Promise<number | null>;
  /** Presses Ctrl+C and says whether the program ended within the time. */
  interrupt(milliseconds: number): Promise<boolean>;
  /** Ends the program and everything it started. Safe to call twice. */
  stop(): Promise<void>;
}

function processes() {
  return execFileSync("ps", ["-A", "-o", "pid=,ppid=,pgid=,stat="], { encoding: "utf8" })
    .trim()
    .split("\n")
    .map((line) => {
      const [pid, parent, group, state] = line.trim().split(/\s+/);
      // "Z" has ended and only waits for its parent to notice.
      const ended = state.startsWith("Z");
      return { pid: Number(pid), parent: Number(parent), group: Number(group), ended };
    });
}

function send(id: number, name: NodeJS.Signals): void {
  try {
    process.kill(id, name);
  } catch {
    // Already ended.
  }
}

/** The ids of everything a process started, directly or not. */
function descendants(pid: number): number[] {
  const all = processes();
  const found = [pid];
  for (const parent of found) {
    for (const one of all) if (one.parent === parent) found.push(one.pid);
  }
  return found.slice(1);
}

// The programs that have not ended yet, each with the folder it was started in.
const unended = new Map<number, string>();

/**
 * Ends the programs that were started in `folder` or below it (by default all), first with
 * Ctrl+C, so that they can clean up, and after 10 seconds by force. It returns only then, so it
 * also works when the test process is about to end.
 */
export function endPrograms(folder?: string): void {
  const chosen = [...unended]
    .filter(([, cwd]) => !folder || cwd === folder || cwd.startsWith(`${folder}${sep}`))
    .map(([pid]) => pid);
  if (chosen.length === 0) return;
  if (windows) {
    for (const pid of chosen) spawnSync("taskkill", ["/pid", String(pid), "/T", "/F"]);
    return;
  }
  // Looked up first: a program's children lose their parent when it ends.
  const ids = chosen.flatMap((pid) => [pid, ...descendants(pid)]);
  for (const id of [...chosen.map((pid) => -pid), ...ids]) send(id, "SIGINT");
  const running = () =>
    processes().some(
      ({ pid, group, ended }) => !ended && (ids.includes(pid) || chosen.includes(group)),
    );
  const pause = new Int32Array(new SharedArrayBuffer(4));
  for (const end = Date.now() + 10_000; Date.now() < end && running();) {
    Atomics.wait(pause, 0, 0, 200);
  }
  for (const id of [...chosen.map((pid) => -pid), ...ids]) send(id, "SIGKILL");
}

// How many characters of a program's output are kept. A test searches all of it, and a command with
// many failures prints hundreds of thousands. The limit is only for a program that never stops.
const kept = 10_000_000;

export function start(
  cwd: string,
  command: string,
  args: string[],
  { env, input }: CommandOptions,
): Program {
  const child = spawn(command, args, {
    cwd,
    env,
    // Its own process group, so that Ctrl+C reaches it as from a terminal.
    detached: !windows,
    stdio: "pipe",
    // `vp` is a script file on Windows.
    shell: windows && command === "vp",
  });

  let output = "";
  let errors = "";
  for (const stream of [child.stdout, child.stderr]) {
    stream.on("data", (chunk) => (output = (output + chunk).slice(-kept)));
  }
  child.stderr.on("data", (chunk) => (errors = (errors + chunk).slice(-kept)));
  child.stdin.on("error", () => {});
  child.stdin.end(input ?? "");

  if (child.pid) unended.set(child.pid, cwd);
  let over = false;
  const ended = new Promise<number | null>((done) => {
    child.once("error", (error) => {
      output += String(error);
      over = true;
      done(null);
    });
    child.once("exit", (code) => {
      unended.delete(child.pid!);
      over = true;
      done(code);
    });
  });

  const signal = (name: NodeJS.Signals, ids: number[]) => {
    if (windows) {
      try {
        execFileSync("taskkill", ["/pid", String(child.pid), "/T", "/F"], { stdio: "ignore" });
      } catch {
        // Already stopped.
      }
      return;
    }
    for (const id of [-child.pid!, ...ids]) send(id, name);
  };

  const interrupt = async (milliseconds: number) => {
    signal("SIGINT", []);
    await Promise.race([ended, sleep(milliseconds, undefined, { ref: false })]);
    return over;
  };

  let stopped = false;
  const stop = async () => {
    if (stopped || !child.pid) return;
    stopped = true;
    // Looked up first: a program's children lose their parent when it ends.
    const started = windows ? [] : descendants(child.pid);
    await interrupt(20_000);
    signal("SIGKILL", started);
    await ended;
  };

  return {
    output: () => stripVTControlCharacters(output),
    errors: () => stripVTControlCharacters(errors),
    running: () => !over,
    ended,
    interrupt,
    stop,
  };
}

export interface Result {
  /** Nothing when the program had to be stopped or could not start. */
  code: number | null;
  output: string;
}

/** Runs a program until it ends. One that is still running after the time limit is stopped. */
export async function execute(
  cwd: string,
  command: string,
  args: string[],
  options: CommandOptions & { minutes?: number },
): Promise<Result> {
  const program = start(cwd, command, args, options);
  const minutes = options.minutes ?? 5;
  const code = await Promise.race([
    program.ended,
    sleep(minutes * 60_000, "too long" as const, { ref: false }),
  ]);
  if (code !== "too long") return { code, output: program.output() };
  await program.stop();
  return { code: null, output: `${program.output()}\nStopped after ${minutes} minutes.` };
}

/** Like `execute`, and fails the test when the program does not succeed. */
export async function run(
  cwd: string,
  command: string,
  args: string[],
  options: CommandOptions & { minutes?: number },
): Promise<string> {
  const { code, output } = await execute(cwd, command, args, options);
  if (code !== 0) {
    throw new Error(
      `"${command} ${args.join(" ")}" failed with exit code ${code}:\n${output.slice(-3000)}`,
    );
  }
  return output;
}
