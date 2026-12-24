import { execFileSync } from "node:child_process";
import {
  chmodSync,
  existsSync,
  mkdirSync,
  mkdtempSync,
  readdirSync,
  readFileSync,
  renameSync,
  rmSync,
  statSync,
  writeFileSync,
} from "node:fs";
import { tmpdir } from "node:os";
import { dirname, join } from "node:path";
import { expect, test } from "@playwright/test";
import { makeTemporaryClone, type TemporaryClone } from "../support/clone.ts";

// Everything these tests create is inside this folder, which each test removes again.
let sandbox: string;
let source: string;
let clones: TemporaryClone[];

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

function clone(): TemporaryClone {
  const made = makeTemporaryClone(source);
  clones.push(made);
  return made;
}

test.beforeEach(() => {
  clones = [];
  sandbox = mkdtempSync(join(tmpdir(), "lights-out-test-"));
  source = join(sandbox, "source");
  mkdirSync(source);
  git(source, "init", "--quiet");
  write(".gitignore", ".env\nbuild/\n");
  write("unchanged.txt", "unchanged\n");
  write("changed.txt", "old\n");
  write("staged.txt", "old\n");
  write("deleted.txt", "deleted\n");
  write("old-name.txt", "renamed\n");
  git(source, "add", "--all");
  git(source, "commit", "--quiet", "--message", "first");
});

test.afterEach(() => {
  for (const made of clones) made.remove();
  rmSync(sandbox, { recursive: true, force: true, maxRetries: 3 });
});

test("the clone has the uncommitted changes and the new files that are not ignored", () => {
  write("changed.txt", "new\n");
  write("staged.txt", "new\n");
  git(source, "add", "staged.txt");
  rmSync(join(source, "deleted.txt"));
  renameSync(join(source, "old-name.txt"), join(source, "new-name.txt"));
  write("new folder/néw file.txt", "new\n");
  write(".env", "SECRET=1\n");
  write("build/output.txt", "output\n");
  const before = git(source, "status", "--porcelain");

  const { path } = clone();

  expect(read(path, "unchanged.txt")).toBe("unchanged\n");
  expect(read(path, "changed.txt")).toBe("new\n");
  expect(read(path, "staged.txt")).toBe("new\n");
  expect(read(path, "new-name.txt")).toBe("renamed\n");
  expect(read(path, "new folder/néw file.txt")).toBe("new\n");
  for (const missing of ["deleted.txt", "old-name.txt", ".env", "build"]) {
    expect(existsSync(join(path, missing)), missing).toBe(false);
  }
  expect(git(source, "status", "--porcelain")).toBe(before);
});

test("the changes are committed, so a worktree of the clone has them too", () => {
  write("changed.txt", "new\n");
  write("added.txt", "added\n");

  const { path, directory } = clone();
  const worktree = join(directory, "worktree");
  git(path, "worktree", "add", "--quiet", "-b", "second", worktree);

  expect(git(path, "status", "--porcelain")).toBe("");
  expect(read(worktree, "changed.txt")).toBe("new\n");
  expect(read(worktree, "added.txt")).toBe("added\n");
});

test("a file that replaced a folder, and a folder that replaced a file, are copied", () => {
  write("folder/inside.txt", "inside\n");
  git(source, "add", "--all");
  git(source, "commit", "--quiet", "--message", "folder");
  rmSync(join(source, "folder"), { recursive: true });
  write("folder", "now a file\n");
  rmSync(join(source, "changed.txt"));
  write("changed.txt/inside.txt", "now a folder\n");

  const { path } = clone();

  expect(read(path, "folder")).toBe("now a file\n");
  expect(read(path, "changed.txt/inside.txt")).toBe("now a folder\n");
});

test("a new executable file stays executable", () => {
  test.skip(process.platform === "win32", "Windows has no executable bit");
  write("run.sh", "#!/bin/sh\n");
  chmodSync(join(source, "run.sh"), 0o755);

  const { path } = clone();

  expect(statSync(join(path, "run.sh")).mode & 0o111).not.toBe(0);
});

test("the clone cannot push back to its source", () => {
  const { path } = clone();

  expect(git(path, "remote")).toBe("");
});

test("removing a clone removes only the folder the helper created", () => {
  const made = clone();
  const neighbour = join(dirname(made.directory), `neighbour-of-${Date.now()}`);
  writeFileSync(neighbour, "keep\n");

  try {
    made.remove();
    made.remove();

    expect(existsSync(made.directory)).toBe(false);
    expect(readFileSync(neighbour, "utf8")).toBe("keep\n");
    expect(read(source, "unchanged.txt")).toBe("unchanged\n");
  } finally {
    rmSync(neighbour, { force: true });
  }
});

test("a failed clone leaves no folder behind", () => {
  const temporary = join(sandbox, "temporary");
  mkdirSync(temporary);
  const names = ["TMPDIR", "TEMP", "TMP"];
  const saved = names.map((name) => process.env[name]);
  for (const name of names) process.env[name] = temporary;

  try {
    expect(() => makeTemporaryClone(join(sandbox, "not-a-repository"))).toThrow();
    expect(readdirSync(temporary)).toEqual([]);
  } finally {
    names.forEach((name, index) => {
      if (saved[index] === undefined) delete process.env[name];
      else process.env[name] = saved[index];
    });
  }
});

test("without a source, the helper clones this repository", () => {
  const made = makeTemporaryClone();
  clones.push(made);

  expect(existsSync(join(made.path, "tests/e2e/support/clone.ts"))).toBe(true);
  expect(existsSync(join(made.path, "tests/e2e/node_modules"))).toBe(false);
});

test("every clone has its own free block of ports for tests", () => {
  const first = clone();
  const second = clone();

  for (const made of [first, second]) {
    expect(made.portBase % 10).toBe(0);
    expect(made.portBase).toBeGreaterThanOrEqual(10000);
    expect(made.portBase).toBeLessThanOrEqual(19990);
    expect(made.env.INSTANCE_PORT_BASE).toBe(String(made.portBase));
  }
  expect(first.portBase).not.toBe(second.portBase);
});

test("programs in a clone get none of this checkout's settings", () => {
  const names = ["WEB_PORT", "TEST_WEB_PORT", "POSTGRES_DB", "PRODUCT_NAME", "INSTANCE_NAME"];
  const saved = names.map((name) => process.env[name]);
  for (const name of names) process.env[name] = "of-this-checkout";

  try {
    const { env } = clone();

    expect(names.filter((name) => name in env)).toEqual([]);
  } finally {
    names.forEach((name, index) => {
      if (saved[index] === undefined) delete process.env[name];
      else process.env[name] = saved[index];
    });
  }
});
