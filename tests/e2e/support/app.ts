import { setTimeout as sleep } from "node:timers/promises";
import { test } from "@playwright/test";
import { cleanEnvironment, execute, start, type Program } from "./commands.ts";
import { instanceName, port, portSettings } from "./instance.ts";
import { describeLock, tryLock } from "./lock.ts";
import { isListening } from "./ports.ts";

// At most this many app stacks run at the same time, over all test processes on this computer.
const limit = 2;

export interface Stacks {
  count: number;
  running: number;
  release(): void;
}

/**
 * Waits until this test may run `count` app stacks, and takes all of them at once, so that two
 * tests never wait for each other. The waiting does not count against the test's time limit. After
 * `maximumWait` milliseconds it fails and says who has the stacks.
 */
export async function reserveStacks(
  count = 1,
  // Only the tests of this function change these.
  { name = "stack", maximumWait = 30 * 60_000 } = {},
): Promise<Stacks> {
  if (count > limit) throw new Error(`At most ${limit} stacks can run`);
  const info = test.info();
  // 0 means that the test has no time limit.
  const own = info.timeout;
  const allow = (milliseconds: number) => {
    if (own > 0) info.setTimeout(own + milliseconds);
  };
  const locks = Array.from({ length: limit }, (_, slot) => `${name}-${slot}`);
  const asked = Date.now();
  let told = false;
  for (;;) {
    const taken: (() => void)[] = [];
    for (const lock of locks) {
      const release = taken.length < count ? tryLock(lock) : undefined;
      if (release) taken.push(release);
    }
    const waited = Date.now() - asked;
    if (taken.length === count) {
      allow(waited);
      return { count, running: 0, release: () => taken.forEach((release) => release()) };
    }
    taken.forEach((release) => release());

    const holders = locks.map((lock) => `  ${describeLock(lock)}`).join("\n");
    const what = `${count} of the ${limit} app stacks that tests on this computer may run`;
    if (waited > maximumWait) {
      throw new Error(
        `Waited ${Math.round(waited / 1000)} s for ${what}. Another test run may hold them:\n${holders}`,
      );
    }
    if (!told) console.log(`${info.title}: waiting for ${what}:\n${holders}`);
    told = true;
    // Room for the next look.
    allow(waited + 60_000);
    await sleep(2000);
  }
}

export interface App {
  /** The clone it runs in. */
  clone: string;
  /** The web app's address. */
  url: string;
  /** The API's own address. */
  apiUrl: string;
  program: Program;
  /** Presses Ctrl+C. The services keep running. */
  stop(): Promise<void>;
}

/** Fails before anything starts when the clone would use ports that are not its own. */
function assertOwnPorts(clone: string): void {
  instanceName(clone);
  for (const name of portSettings) {
    const value = port(clone, name);
    // 10000 to 19999 belong to tests, 20000 to 29999 to worktrees.
    if (value < 10000 || value > 29999) {
      throw new Error(`${name} of the clone is ${value}, which may be a port of this computer`);
    }
  }
}

const answer = (url: string) =>
  fetch(url, { signal: AbortSignal.timeout(10_000) }).catch(() => undefined);

/**
 * Starts everything with the documented command and waits until it can be used. `test` starts
 * the production builds that the browser tests use.
 */
export async function startApp(
  stacks: Stacks,
  clone: string,
  mode: "development" | "test" = "development",
): Promise<App> {
  assertOwnPorts(clone);
  if (stacks.running >= stacks.count) throw new Error("Reserve a stack before starting one");

  const development = mode === "development";
  const url = `http://127.0.0.1:${port(clone, development ? "WEB_PORT" : "TEST_WEB_PORT")}`;
  const apiUrl = `http://127.0.0.1:${port(clone, development ? "API_PORT" : "TEST_API_PORT")}`;
  const program = development
    ? start(clone, "vp", ["run", "start"], { env: cleanEnvironment() })
    : start(clone, "node", ["scripts/start.ts", "--test"], { env: cleanEnvironment() });
  stacks.running++;
  let stopped = false;
  const stop = async () => {
    if (stopped) return;
    stopped = true;
    await program.stop();
    stacks.running--;
  };

  const ready = development
    ? async () =>
        (await answer(`${url}/`))?.ok &&
        // Any answer: the API has no page of its own.
        (await answer(`${apiUrl}/`)) !== undefined &&
        (await answer(`http://127.0.0.1:${port(clone, "MAIL_WEB_PORT")}/`))?.ok &&
        (await isListening(port(clone, "SMTP_PORT"))) &&
        (await isListening(port(clone, "POSTGRES_PORT")))
    : async () =>
        (await answer(`${url}/`))?.ok &&
        (await answer(`http://127.0.0.1:${port(clone, "TEST_OFFLINE_WEB_PORT")}/`))?.ok &&
        (await answer(`${apiUrl}/`)) !== undefined;

  try {
    const deadline = Date.now() + 5 * 60_000;
    while (Date.now() < deadline && program.running()) {
      if (await ready()) return { clone, url, apiUrl, program, stop };
      await sleep(500);
    }
    throw new Error(`The app did not start:\n${program.output().slice(-3000)}`);
  } catch (error) {
    await stop();
    throw error;
  }
}

/** The documented command that stops the local services and keeps their data. */
export async function stopServices(clone: string): Promise<void> {
  const { code, output } = await execute(clone, "vp", ["run", "stop"], {
    env: cleanEnvironment(),
  });
  if (code !== 0) throw new Error(`"vp run stop" failed:\n${output.slice(-3000)}`);
}

/**
 * Runs `use` with the started app, then leaves nothing running: it presses Ctrl+C and stops the
 * services, which keeps their data.
 */
export async function withApp(clone: string, use: (app: App) => Promise<void>): Promise<void> {
  const stacks = await reserveStacks();
  try {
    const app = await startApp(stacks, clone);
    try {
      await use(app);
    } finally {
      await app.stop();
    }
    await stopServices(clone);
  } finally {
    stacks.release();
  }
}
