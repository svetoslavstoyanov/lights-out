// Runs the browser tests: vp run test:e2e [<file>] [other options of Playwright]
// Tests of pages get their own copy of the app, which is stopped afterwards.
import { spawnSync } from "node:child_process";
import { join } from "node:path";
import { runCommand, startProgram } from "./programs.ts";
import { loadAppSettings, portNames, root } from "./settings.ts";
import { startTestMode } from "./start.ts";

const playwright = ["node_modules/@playwright/test/cli.js", "test"];
const cwd = join(root, "tests/e2e");

/**
 * How long the tests may take after Ctrl+C to stop their containers and remove their copies of the
 * project, in milliseconds.
 */
export const testGrace = 30_000;

/** Whether the tests that Playwright lists need the app. Those of the tooling start their own. */
export const needsApp = (list: string) => /^\s*\[(browser|outage)\]/m.test(list);

if (import.meta.main) {
  await runCommand(async () => {
    const args = process.argv.slice(2);
    const settings = loadAppSettings();
    const ports = Object.fromEntries(portNames.map((name) => [name, settings[name]]));
    const env = { ...process.env, ...ports };

    // Only Playwright knows which tests its options choose.
    const { stdout } = spawnSync(
      process.execPath,
      [...playwright, ...args, "--list", "--reporter=list"],
      { cwd, env, encoding: "utf8" },
    );
    const app = needsApp(stdout) ? await startTestMode() : undefined;

    const tests = startProgram(process.execPath, [...playwright, ...args], {
      cwd,
      // Docker has chosen the port, so no setting has it.
      env: { ...env, TEST_MAIL_URL: app?.mailUrl },
      stdio: "inherit",
      grace: testGrace,
    });
    process.exitCode = (await Promise.race([tests.ended, ...(app ? [app.ended] : [])])) ?? 1;
  });
}
