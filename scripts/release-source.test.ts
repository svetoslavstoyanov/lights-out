import { spawnSync } from "node:child_process";
import { mkdtempSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { afterEach, beforeEach, expect, it } from "vite-plus/test";

const own = { full_name: "owner/lights-out" };

let folder: string;
beforeEach(() => {
  folder = mkdtempSync(join(tmpdir(), "lights-out-release-"));
});
afterEach(() => rmSync(folder, { recursive: true, force: true }));

/** Runs the script as GitHub does, with the text of the event in a file. */
function check(event: string) {
  const path = join(folder, "event.json");
  writeFileSync(path, event);
  const script = join(import.meta.dirname, "release-source.ts");
  const env = { ...process.env, GITHUB_EVENT_PATH: path };
  return spawnSync(process.execPath, [script], { env, encoding: "utf8" });
}

const pullRequest = (base: string, ref: string, repo: typeof own | null) =>
  JSON.stringify({ pull_request: { base: { ref: base, repo: own }, head: { ref, repo } } });

// The other pull requests are in tests/e2e/tooling/us3-workflow.spec.ts.
it("accepts into develop a branch of a deleted fork", () => {
  const { status, stderr } = check(pullRequest("develop", "fix", null));

  expect(status, stderr).toBe(0);
});

it("refuses into main a branch named Develop, and says what is allowed", () => {
  const { status, stderr } = check(pullRequest("main", "Develop", own));

  expect(status).toBe(1);
  expect(stderr).toBe("Only the branch develop of this repository can be merged into main.\n");
});

it.each([
  ["an event that is not JSON", "{"],
  ["an event without a pull request", "{}"],
])("fails with %s", (_, event) => {
  expect(check(event).status).toBe(1);
});
