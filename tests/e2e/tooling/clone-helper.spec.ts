import { execFileSync } from "node:child_process";
import { existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { dirname, join } from "node:path";
import { expect, test } from "@playwright/test";
import { makeTemporaryClone, type TemporaryClone } from "../support/clone.ts";

// Everything these tests create is inside this folder, which each test removes again.
let sandbox: string;
let source: string;
let made: TemporaryClone | undefined;

function git(directory: string, ...args: string[]): string {
  return execFileSync(
    "git",
    [
      "-c",
      "user.name=Test",
      "-c",
      "user.email=test@localhost",
      "-c",
      "commit.gpgsign=false",
    ].concat(args),
    { cwd: directory, encoding: "utf8" },
  );
}

function write(path: string, text: string): void {
  mkdirSync(dirname(join(source, path)), { recursive: true });
  writeFileSync(join(source, path), text);
}

function read(directory: string, path: string): string {
  return readFileSync(join(directory, path), "utf8").replaceAll("\r\n", "\n");
}

test.beforeEach(() => {
  sandbox = mkdtempSync(join(tmpdir(), "lights-out-test-"));
  source = join(sandbox, "source");
  mkdirSync(source);
  git(source, "init", "--quiet");
  write(".gitignore", ".env\nbuild/\n");
  write("unchanged.txt", "unchanged\n");
  write("changed.txt", "old\n");
  write("deleted.txt", "deleted\n");
  git(source, "add", "--all");
  git(source, "commit", "--quiet", "--message", "first");
});

test.afterEach(() => {
  made?.remove();
  rmSync(sandbox, { recursive: true, force: true, maxRetries: 3 });
});

// The tests of the commands run in a clone. Were it without the uncommitted work, they would test
// other files than these, and pass wrongly. With a remote, they could push into this checkout.
test("the clone has the uncommitted work, committed for its worktrees, and no way back", () => {
  write("changed.txt", "new\n");
  rmSync(join(source, "deleted.txt"));
  write("new folder/néw file.txt", "new\n");
  write(".env", "SECRET=1\n");
  write("build/output.txt", "output\n");
  const before = git(source, "status", "--porcelain");

  made = makeTemporaryClone(source);
  const { path } = made;

  expect(read(path, "unchanged.txt")).toBe("unchanged\n");
  expect(read(path, "changed.txt")).toBe("new\n");
  expect(read(path, "new folder/néw file.txt")).toBe("new\n");
  for (const missing of ["deleted.txt", ".env", "build"]) {
    expect(existsSync(join(path, missing)), missing).toBe(false);
  }
  expect(git(path, "status", "--porcelain")).toBe("");
  expect(git(path, "remote")).toBe("");
  expect(git(source, "status", "--porcelain")).toBe(before);
});
