import { defineConfig, devices } from "@playwright/test";

// The port is a setting of this checkout, so it is never written here.
const port = process.env.TEST_WEB_PORT;
const page = {
  ...devices["Desktop Chrome"],
  baseURL: port ? `http://127.0.0.1:${port}` : undefined,
  trace: "retain-on-failure" as const,
};

// Set by the tests that run `vp run verify` in a temporary clone (support/verify.ts). The run inside
// the clone leaves out the tests that make clones and apps of their own, which already run outside
// it and would otherwise start themselves again without end. It also writes a report that says
// which projects ran.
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
