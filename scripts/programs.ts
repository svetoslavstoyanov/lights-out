// Runs other programs for the project's commands, and leaves none of them behind.
import { spawn, spawnSync, type ChildProcess, type StdioOptions } from "node:child_process";
import { setTimeout as sleep } from "node:timers/promises";

const windows = process.platform === "win32";

export interface ProgramOptions {
  cwd: string;
  env: NodeJS.ProcessEnv;
  stdio?: StdioOptions;
  /** How long it may take to end by itself when it is stopped, in milliseconds. */
  grace?: number;
}

export interface Program {
  process: ChildProcess;
  /** Settles when the program has ended, with its exit code. Nothing when it could not start. */
  ended: Promise<number | null>;
  /**
   * Ends it and everything it started, after `grace` milliseconds by force, by default its own. `dotnet watch` always
   * needs that: without a terminal of its own, it only passes Ctrl+C on to the API.
   */
  stop(grace?: number): Promise<void>;
}

// Without these, .NET leaves idle build programs running for later builds.
const noBuildServers = { MSBUILDDISABLENODEREUSE: "1", UseSharedCompilation: "false" };

const running = new Set<Program>();
let interrupted = false;

/** Whether this command is ending, because of Ctrl+C or another signal. */
export const isStopping = () => interrupted;

/** The ids of everything a program started, directly or not. Not on Windows. */
function findDescendants(id: number): number[] {
  const { stdout } = spawnSync("ps", ["-A", "-o", "pid=,ppid="], { encoding: "utf8" });
  const processes = stdout
    .trim()
    .split("\n")
    .map((line) => line.trim().split(/\s+/).map(Number));
  const found = [id];
  for (const parent of found) {
    for (const [child, of] of processes) if (of === parent) found.push(child);
  }
  return found.slice(1);
}

function signal(id: number, name: NodeJS.Signals): void {
  try {
    process.kill(id, name);
  } catch {
    // Already ended.
  }
}

async function stopProgram({ process: child, ended }: Program, grace: number): Promise<void> {
  if (!child.pid) return;
  const id = child.pid;
  const wait = () => Promise.race([ended, sleep(grace, undefined, { ref: false })]);
  if (windows) {
    // Windows has no polite way to end another program. Ctrl+C has reached it already.
    if (interrupted) await wait();
    spawnSync("taskkill", ["/pid", String(id), "/T", "/F"], { stdio: "ignore" });
  } else {
    // Looked up first, because a program that ends leaves what it started without a parent.
    const all = [id, ...findDescendants(id)];
    // The terminal sends Ctrl+C to every program itself. A second one would cut the cleanup short.
    if (!interrupted) for (const one of all) signal(one, "SIGINT");
    await wait();
    for (const one of all) signal(one, "SIGKILL");
  }
  await ended;
}

/** Starts a program that keeps running. It gets no input, and the terminal shows its output. */
export function startProgram(command: string, args: string[], options: ProgramOptions): Program {
  if (interrupted) throw new Error("Stopped.");
  const child = spawn(command, args, {
    stdio: ["ignore", "inherit", "inherit"],
    ...options,
    env: { ...options.env, ...noBuildServers },
  });
  const program: Program = {
    process: child,
    ended: new Promise((done) => {
      child.once("error", () => done(null)).once("exit", done);
    }),
    stop: (grace = options.grace ?? 3000) => stopProgram(program, grace),
  };
  running.add(program);
  void program.ended.then(() => running.delete(program));
  return program;
}

/** Runs a program to its end. The error names only the program: arguments may hold settings. */
export async function run(command: string, args: string[], options: ProgramOptions): Promise<void> {
  if ((await startProgram(command, args, options).ended) !== 0) {
    throw new Error(`This failed: ${command}`);
  }
}

const stopAll = () => Promise.all([...running].map((program) => program.stop()));

const cleanups: (() => void)[] = [];

/** Adds what the command does last, after an error and after Ctrl+C too. */
export const atEnd = (cleanup: () => void) => cleanups.push(cleanup);

/**
 * Runs one of the project's commands. An error becomes its message and exit code 1. At the end,
 * after an error and after Ctrl+C, everything it started is stopped.
 */
export async function runCommand(task: () => Promise<void>): Promise<void> {
  process.on("SIGINT", () => {
    const first = !interrupted;
    interrupted = true;
    if (first) void stopAll();
  });
  // The terminal was closed, or another program ends this one.
  for (const name of ["SIGTERM", "SIGHUP"] as const) {
    process.on(name, () => {
      void stopAll();
      interrupted = true;
    });
  }

  try {
    await task();
  } catch (error) {
    // Ctrl+C may have ended a check that this command waited for without hearing the signal itself.
    // It hears it now, and then the error is not a problem to report.
    await sleep(50);
    if (!interrupted) console.error((error as Error).message);
    process.exitCode = interrupted ? 130 : 1;
  }
  await stopAll();
  for (const cleanup of cleanups) cleanup();
}
