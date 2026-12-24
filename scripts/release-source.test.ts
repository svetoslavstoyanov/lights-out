import { spawnSync } from "node:child_process";
import { mkdtempSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { afterEach, beforeEach, expect, it } from "vite-plus/test";

const own = { full_name: "owner/lights-out" };
const fork = { full_name: "somebody/lights-out" };

let folder: string;
beforeEach(() => {
  folder = mkdtempSync(join(tmpdir(), "lights-out-release-"));
});
afterEach(() => rmSync(folder, { recursive: true, force: true }));

/** Runs the script as GitHub does, with the text of the event in a file. */
function check(event?: string) {
  const { GITHUB_EVENT_PATH: _, ...env } = process.env;
  if (event !== undefined) {
    env.GITHUB_EVENT_PATH = join(folder, "event.json");
    writeFileSync(env.GITHUB_EVENT_PATH, event);
  }
  const script = join(import.meta.dirname, "release-source.ts");
  return spawnSync(process.execPath, [script], { env, encoding: "utf8" });
}

const pullRequest = (base: string, ref: string, repo: typeof own | null) =>
  JSON.stringify({ pull_request: { base: { ref: base, repo: own }, head: { ref, repo } } });

it.each([
  ["main", "develop", own],
  ["develop", "fix", own],
  ["develop", "main", fork],
  ["develop", "fix", null],
])("accepts into %s the branch %s of %o", (base, ref, repo) => {
  const { status, stderr } = check(pullRequest(base, ref, repo));

  expect(status, stderr).toBe(0);
});

it.each([
  ["fix", own],
  ["Develop", own],
  ["develop", fork],
  ["develop", null],
])("refuses into main the branch %s of %o, and says what is allowed", (ref, repo) => {
  const { status, stderr } = check(pullRequest("main", ref, repo));

  expect(status).toBe(1);
  expect(stderr).toBe("Only the branch develop of this repository can be merged into main.\n");
});

it.each([
  ["no event", undefined],
  ["an event that is not JSON", "{"],
  ["an event without a pull request", "{}"],
])("fails with %s", (_, event) => {
  expect(check(event).status).toBe(1);
});
