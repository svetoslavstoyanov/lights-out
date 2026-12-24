import { execFileSync } from "node:child_process";
import { existsSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { pathToFileURL } from "node:url";
import { expect, test } from "@playwright/test";

// Ctrl+C makes Playwright abandon a test, so that its own `finally` never runs. The test support
// must still remove the temporary clone and end the programs that run in it.
// Not in clone-helper.spec.ts: the helper tests run inside clones too, and the test of the three
// parts of verify:tooling depends on how many there are.

const support = (name: string) => pathToFileURL(join(import.meta.dirname, "../support", name));

test("a process that ends without removing its clone leaves no folder and no program", async () => {
  test.skip(process.platform === "win32", "Ctrl+C cannot be sent to a program on Windows");
  const sandbox = mkdtempSync(join(tmpdir(), "lights-out-test-"));
  const script = join(sandbox, "abandon.mjs");
  const pidFile = join(sandbox, "pid");
  const program = `require("fs").writeFileSync(process.argv[1], String(process.pid)); setInterval(() => {}, 1000)`;
  writeFileSync(
    script,
    `import { existsSync, readFileSync } from "node:fs";
import { makeTemporaryClone } from "${support("clone.ts")}";
import { start } from "${support("commands.ts")}";
const [program, pidFile] = process.argv.slice(2);
const clone = makeTemporaryClone();
start(clone.path, process.execPath, ["-e", program, pidFile], { env: clone.env });
while (!existsSync(pidFile) || !readFileSync(pidFile, "utf8")) {
  await new Promise((done) => setTimeout(done, 100));
}
console.log(clone.directory);
process.exit(0);
`,
  );

  let pid = 0;
  const runs = () => {
    try {
      return pid > 0 && process.kill(pid, 0);
    } catch {
      return false;
    }
  };
  try {
    const output = execFileSync(process.execPath, [script, program, pidFile], {
      encoding: "utf8",
      timeout: 60_000,
    });
    pid = Number(readFileSync(pidFile, "utf8"));

    expect(existsSync(output.trim()), "the temporary folder").toBe(false);
    await expect.poll(runs, { message: "the program still runs" }).toBe(false);
  } finally {
    if (runs()) process.kill(pid, "SIGKILL");
    rmSync(sandbox, { recursive: true, force: true });
  }
});
