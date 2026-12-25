// The locks that tests share (support/lock.ts), when a crashed run left one behind and several
// processes want it at once. They compete in a temporary folder of their own.
import { execFile, spawnSync } from "node:child_process";
import { mkdtempSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { promisify } from "node:util";
import { expect, test } from "@playwright/test";

// Takes the lock again and again. Every second time it "crashes": it leaves the lock behind with a
// process that has ended as its owner.
const competitor = `
const { mkdirSync, rmdirSync, writeFileSync } = await import("node:fs");
const { join } = await import("node:path");
const { tmpdir } = await import("node:os");
const [module, ended] = process.argv.slice(1);
const { tryLock } = await import(module);
const nap = () => new Promise((done) => setTimeout(done, 5));
const held = join(tmpdir(), "held");
const result = { taken: 0, together: 0, errors: [] };
const end = Date.now() + 3000;
while (Date.now() < end) {
  try {
    const release = tryLock("contested");
    if (!release) continue;
    result.taken++;
    try {
      mkdirSync(held);
      await nap();
      rmdirSync(held);
    } catch {
      result.together++;
    }
    if (result.taken % 2) {
      writeFileSync(join(tmpdir(), "lights-out-test-locks", "contested", "owner"), ended);
      await nap();
    } else release();
  } catch (error) {
    result.errors.push(error.code);
  }
}
console.log(JSON.stringify(result));
`;

test("processes that compete for an abandoned lock never hold it together", async () => {
  const folder = mkdtempSync(join(tmpdir(), "lights-out-lock-test-"));
  // The temporary folder of Linux and macOS, and of Windows.
  const env = { ...process.env, TMPDIR: folder, TEMP: folder, TMP: folder };
  const ended = String(spawnSync(process.execPath, ["-e", ""]).pid);
  const module = new URL("../support/lock.ts", import.meta.url).href;
  try {
    const results = await Promise.all(
      Array.from({ length: 8 }, async () => {
        const args = ["--input-type=module", "-e", competitor, module, ended];
        const { stdout } = await promisify(execFile)(process.execPath, args, { env });
        return JSON.parse(stdout) as { taken: number; together: number; errors: string[] };
      }),
    );
    expect(results.reduce((sum, result) => sum + result.taken, 0)).toBeGreaterThan(100);
    expect(results.reduce((sum, result) => sum + result.together, 0)).toBe(0);
    expect(results.flatMap((result) => result.errors)).toEqual([]);
  } finally {
    rmSync(folder, { recursive: true, force: true });
  }
});
