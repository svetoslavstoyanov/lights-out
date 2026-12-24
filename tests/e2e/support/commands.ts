import { execFileSync, spawn } from "node:child_process";
import { delimiter, resolve, sep } from "node:path";
import { setTimeout as sleep } from "node:timers/promises";
import { stripVTControlCharacters } from "node:util";

export const repositoryRoot = resolve(import.meta.dirname, "../../..");

const windows = process.platform === "win32";

// Settings of this checkout would win over a clone's own. The last group is set by test runners,
// and Git's variables would send commands to the wrong repository.
const inherited =
  /^(PRODUCT_|SUPPORT_EMAIL$|POSTGRES_|INSTANCE_|ENABLE_TEST_LANGUAGE$|COMPOSE_|ConnectionStrings__|API_INTERNAL_URL$|APP_VERSION$|(PORT|HOST|ORIGIN)$|TEST_WORKER_INDEX$|TEST_PARALLEL_INDEX$|FORCE_COLOR$|GIT_(DIR|WORK_TREE|INDEX_FILE|COMMON_DIR|OBJECT_DIRECTORY)$)|_PORT$/;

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
  running(): boolean;
  /** Settles when the program has ended, with its exit code. */
  ended: Promise<number | null>;
  /** Presses Ctrl+C and says whether the program ended within the time. */
  interrupt(milliseconds: number): Promise<boolean>;
  /** Ends the program and everything it started. Safe to call twice. */
  stop(): Promise<void>;
}

/** The ids of everything a process started, directly or not. */
function descendants(pid: number): number[] {
  const parents = execFileSync("ps", ["-A", "-o", "pid=,ppid="], { encoding: "utf8" })
    .trim()
    .split("\n")
    .map((line) => line.trim().split(/\s+/).map(Number));
  const found = [pid];
  for (const parent of found) {
    for (const [child, of] of parents) if (of === parent) found.push(child);
  }
  return found.slice(1);
}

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
  for (const stream of [child.stdout, child.stderr]) {
    stream.on("data", (chunk) => (output = (output + chunk).slice(-200_000)));
  }
  child.stdin.on("error", () => {});
  child.stdin.end(input ?? "");

  let over = false;
  const ended = new Promise<number | null>((done) => {
    child.once("error", (error) => {
      output += String(error);
      over = true;
      done(null);
    });
    child.once("exit", (code) => {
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
    for (const id of [-child.pid!, ...ids]) {
      try {
        process.kill(id, name);
      } catch {
        // Already stopped.
      }
    }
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
