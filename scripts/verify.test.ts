import { afterEach, beforeEach, expect, it, vi } from "vite-plus/test";
import { browserRuns, capture, runSteps, summarize, toolingRuns } from "./verify.ts";

const passes = async () => {};
const fails = async () => {
  throw new Error("What went wrong");
};

beforeEach(() => {
  vi.spyOn(console, "log").mockImplementation(() => {});
  vi.spyOn(console, "error").mockImplementation(() => {});
});
afterEach(() => vi.restoreAllMocks());

it("runs every step after a failed one, and names all that failed", async () => {
  const last = vi.fn(passes);

  expect(
    await runSteps([
      { name: "format", run: fails },
      { name: "lint", run: passes },
      { name: "types", run: fails },
      { name: "tests", run: last },
    ]),
  ).toEqual(["format", "types"]);
  expect(last).toHaveBeenCalledOnce();
  expect(console.error).toHaveBeenCalledWith("What went wrong");
});

it("leaves out a step only when the step that it needs failed", async () => {
  const size = vi.fn(passes);

  expect(
    await runSteps([
      { name: "build", run: fails },
      { name: "page size", run: size, needs: "build" },
    ]),
  ).toEqual(["build"]);
  expect(size).not.toHaveBeenCalled();

  expect(
    await runSteps([
      { name: "lint", run: fails },
      { name: "build", run: passes },
      { name: "page size", run: size, needs: "build" },
    ]),
  ).toEqual(["lint"]);
  expect(size).toHaveBeenCalledOnce();
});

it("keeps what a program prints, errors in their place, and its exit code", async () => {
  const code = 'console.log("one"); console.error("two"); console.log("three"); process.exit(3);';

  expect(await capture(process.execPath, ["-e", code])).toEqual({
    code: 3,
    output: "one\ntwo\nthree\n",
  });
});

it("ends with every part, and how to run each failed one alone", () => {
  expect(
    summarize([
      { name: "web", passed: false, seconds: 18.2 },
      { name: "api", passed: true, seconds: 57 },
      { name: "secrets", passed: false, seconds: 1 },
    ]),
  ).toBe(`FAILED  web (18 s)
passed  api (57 s)
FAILED  secrets (1 s)

Run a failed part alone:
  vp run verify:web
  vp run verify:secrets`);
});

it("ends without a command when every part passed", () => {
  expect(summarize([{ name: "web", passed: true, seconds: 18 }])).toBe(
    "passed  web (18 s)\n\nAll checks passed.",
  );
});

it("runs the tooling tests that must run alone after the others, with the same options", () => {
  const [together, alone] = toolingRuns(["--shard=2/3"]);

  expect(together.args).toEqual(["--project=tooling", "--shard=2/3", "--grep-invert=@alone"]);
  expect(together.env).toEqual({});
  // One worker, and a part that got none of them passes. Its own folders keep the first reports.
  expect(alone.args).toEqual([
    "--project=tooling",
    "--shard=2/3",
    "--grep=@alone",
    "--workers=1",
    "--pass-with-no-tests",
    "--output=test-results/tooling-alone",
  ]);
  expect(alone.env).toEqual({ PLAYWRIGHT_HTML_OUTPUT_DIR: "playwright-report/alone" });
});

it("runs the tests with a stopped service after the other browser tests, in the same part", () => {
  const [pages, outage] = browserRuns(["--shard=2/2"]);

  expect(pages).toMatchObject({ args: ["--project=browser", "--shard=2/2"], env: {} });
  // Without `--no-deps`, Playwright would run every browser test again, uncut. A part that got none
  // of these passes. Their own folders keep the first reports.
  expect(outage.args).toEqual([
    "--project=outage",
    "--no-deps",
    "--pass-with-no-tests",
    "--output=test-results/outage",
    "--shard=2/2",
  ]);
  expect(outage.env).toEqual({ PLAYWRIGHT_HTML_OUTPUT_DIR: "playwright-report/outage" });
});
