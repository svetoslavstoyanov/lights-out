import { execFileSync } from "node:child_process";
import { readFileSync, writeFileSync } from "node:fs";
import { basename, join } from "node:path";
import { expect, test } from "@playwright/test";
import { reserveStacks, startApp, stopServices, type App, type Stacks } from "../support/app.ts";
import { makeTemporaryClone } from "../support/clone.ts";
import { cleanEnvironment, execute, repositoryRoot } from "../support/commands.ts";
import { hasTable, makeTable, rows } from "../support/database.ts";
import {
  changeSetting,
  containers,
  instanceName,
  instanceSetting,
  port,
  portSettings,
} from "../support/instance.ts";
import { discard, install } from "../support/prepared.ts";

/** Waits for all of them, also when one fails, so that nothing is left half done. */
async function both<T>(first: Promise<T>, second: Promise<T>): Promise<[T, T]> {
  const results = await Promise.allSettled([first, second]);
  const failed = results.find((result) => result.status === "rejected");
  if (failed) throw failed.reason;
  return results.map((result) => (result as PromiseFulfilledResult<T>).value) as [T, T];
}

/** Starts both copies, keeping what did start in `apps` for stopping. */
async function startBoth(stacks: Stacks, copies: string[], apps: App[]): Promise<void> {
  const [first, second] = copies.map(async (copy) => {
    const app = await startApp(stacks, copy);
    apps.push(app);
    return app;
  });
  await both(first, second);
  apps.sort((a, b) => copies.indexOf(a.clone) - copies.indexOf(b.clone));
}

function expectSeparate(first: string, second: string): void {
  for (const name of ["INSTANCE_NAME", "POSTGRES_DB"]) {
    expect(instanceSetting(first, name), name).not.toBe(instanceSetting(second, name));
  }
  const ports = [first, second].flatMap((copy) => portSettings.map((name) => port(copy, name)));
  expect(new Set(ports).size, `ports of both copies: ${ports.join(" ")}`).toBe(ports.length);
}

const text = async (app: App) => (await fetch(`${app.url}/`)).text();

/**
 * Both run. Resetting the second database and then stopping the second copy changes nothing
 * in the first.
 */
async function expectIndependent(copies: string[], apps: App[], env: NodeJS.ProcessEnv) {
  const [first, second] = copies;
  makeTable(first, "qa_first");
  makeTable(second, "qa_second");

  const reset = await execute(second, "vp", ["run", "db:reset", "--yes"], { env, minutes: 3 });

  expect(reset.code, reset.output).toBe(0);
  expect(hasTable(second, "qa_second"), "the reset database").toBe(false);
  expect(rows(first, "qa_first"), "the other database").toBe("by hand");

  await apps[1].stop();
  await stopServices(second);

  expect(containers(instanceName(second)), "services of the stopped copy").toEqual([]);
  expect((await fetch(`${apps[0].url}/`)).ok, "the other copy still answers").toBe(true);
  expect(rows(first, "qa_first")).toBe("by hand");
}

async function stopAll(apps: App[]): Promise<void> {
  await Promise.allSettled(apps.map((app) => app.stop()));
}

test("US5-AS5 FR-022 two worktrees install, run the app and run a browser test at once", async () => {
  test.setTimeout(45 * 60_000);
  const clone = makeTemporaryClone();
  const copies = ["first", "second"].map((name) => join(clone.directory, name));
  // A worktree gets its ports without being told which.
  const env = cleanEnvironment();
  const apps: App[] = [];
  let stacks: Stacks | undefined;

  try {
    // As in the README's and the quickstart's second copy: the checkout that runs these tests may
    // be on `try/second` itself, and then so is its clone.
    execFileSync("git", ["switch", "--quiet", "--force-create", "try/second"], {
      cwd: clone.path,
      env,
      stdio: "pipe",
    });
    const included = readFileSync(join(repositoryRoot, ".worktreeinclude"), "utf8").split(/\r?\n/);
    expect(included).toContain(".env");
    expect(included.filter((line) => /instance/.test(line) && !line.startsWith("#"))).toEqual([]);
    for (const copy of copies) {
      // A name that no developer has, as the clone has the branch of the checkout it came from.
      const branch = `qa/${basename(clone.directory)}-${basename(copy)}`;
      execFileSync("git", ["worktree", "add", "--quiet", "-b", branch, copy], {
        cwd: clone.path,
        env,
        stdio: "pipe",
      });
    }

    await both(install(copies[0], env), install(copies[1], env));

    expectSeparate(copies[0], copies[1]);
    for (const copy of copies) {
      const base = port(copy, "WEB_PORT");
      expect(base % 10).toBe(0);
      expect(base).toBeGreaterThanOrEqual(20000);
      expect(base).toBeLessThanOrEqual(29990);
      expect(portSettings.map((name) => port(copy, name))).toEqual(
        portSettings.map((_, offset) => base + offset),
      );
    }
    // Each copy's own product name shows which app answers.
    const products = ["Qa First Copy", "Qa Second Copy"];
    copies.forEach((copy, index) => {
      changeSetting(join(copy, ".env"), "PRODUCT_NAME", products[index]);
    });

    stacks = await reserveStacks(2);
    await startBoth(stacks, copies, apps);
    expect(await text(apps[0])).toContain(products[0]);
    expect(await text(apps[1])).toContain(products[1]);
    await expectIndependent(copies, apps, env);
    await apps[0].stop();
    await stopServices(copies[0]);

    copies.forEach((copy, index) => {
      writeFileSync(
        join(copy, "tests/e2e/browser/qa-copy.spec.ts"),
        `import { expect, test } from "@playwright/test";

test("the app of this copy answers", async ({ page }) => {
  await page.goto("/");

  await expect(page.locator("body")).toContainText("${products[index]}");
});
`,
      );
    });
    const tests = (copy: string) =>
      execute(copy, "vp", ["run", "test:e2e", "browser/qa-copy.spec.ts"], { env, minutes: 10 });

    const results = await both(tests(copies[0]), tests(copies[1]));

    for (const result of results) {
      expect(result.code, result.output).toBe(0);
      expect(result.output).toContain("1 passed");
    }
  } finally {
    await stopAll(apps);
    stacks?.release();
    discard(clone, copies);
  }
});

test("US5-AS5 two plain clones share no database, and neither stops the other", async () => {
  test.setTimeout(45 * 60_000);
  const clones = [makeTemporaryClone(), makeTemporaryClone()];
  const copies = clones.map((clone) => clone.path);
  const apps: App[] = [];
  let stacks: Stacks | undefined;

  try {
    await both(install(copies[0], clones[0].env), install(copies[1], clones[1].env));

    expectSeparate(copies[0], copies[1]);

    stacks = await reserveStacks(2);
    await startBoth(stacks, copies, apps);
    await expectIndependent(copies, apps, cleanEnvironment());
    await apps[0].stop();
    await stopServices(copies[0]);
  } finally {
    await stopAll(apps);
    stacks?.release();
    for (const clone of clones) discard(clone);
  }
});
