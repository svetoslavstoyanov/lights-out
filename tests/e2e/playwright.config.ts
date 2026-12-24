import { defineConfig, devices } from "@playwright/test";

// The port is a setting of this checkout, so it is never written here.
const port = process.env.TEST_WEB_PORT;
const page = {
  ...devices["Desktop Chrome"],
  baseURL: port ? `http://127.0.0.1:${port}` : undefined,
  trace: "retain-on-failure" as const,
};

export default defineConfig({
  forbidOnly: !!process.env.CI,
  reporter: process.env.CI ? [["list"], ["html", { open: "never" }]] : "list",
  projects: [
    // Commands and tooling. Needs no other project.
    { name: "tooling", testDir: "tooling", use: page },
    // Pages. These share one running copy of the app.
    { name: "browser", testDir: "browser", use: page },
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
