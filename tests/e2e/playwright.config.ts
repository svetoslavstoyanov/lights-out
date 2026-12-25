import { defineConfig, devices } from "@playwright/test";

// The port is a setting of this checkout, so it is never written here.
const port = process.env.TEST_WEB_PORT;
const page = {
  ...devices["Desktop Chrome"],
  baseURL: port ? `http://127.0.0.1:${port}` : undefined,
  trace: "retain-on-failure" as const,
};

// Set by the tests that run the check commands in a temporary clone (support/verify.ts). The run
// inside the clone leaves out the tests that start apps of their own, which already run outside it:
// the tooling tests would start themselves again without end, and the others would wait for an app
// stack that the outer test holds. It also writes a report that says which tests ran.
const nested = !!process.env.E2E_NESTED;

export default defineConfig({
  forbidOnly: !!process.env.CI,
  reporter: nested
    ? [["list"], ["json", { outputFile: `playwright-report/nested-${process.pid}.json` }]]
    : process.env.CI
      ? [["list"], ["html", { open: "never" }]]
      : "list",
  projects: [
    // Commands and tooling. Needs no other project.
    {
      name: "tooling",
      testDir: "tooling",
      testMatch: nested ? "*-helper.spec.ts" : undefined,
      // A folder of its own, because a run empties its folders when it starts, and `verify` may
      // run this project at the same time as the others.
      outputDir: "test-results/tooling",
      use: page,
    },
    // Pages. These share one running copy of the app.
    {
      name: "browser",
      testDir: "browser",
      testIgnore: nested ? ["us2-logs.spec.ts", "us6-colour.spec.ts"] : [],
      use: page,
    },
    // Pages while a service is stopped: one at a time, after every browser test.
    {
      name: "outage",
      testDir: "outage",
      dependencies: ["browser"],
      workers: 1,
      use: page,
    },
  ],
});
