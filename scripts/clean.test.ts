import { spawnSync } from "node:child_process";
import {
  copyFileSync,
  existsSync,
  mkdirSync,
  mkdtempSync,
  readdirSync,
  readFileSync,
  rmSync,
  symlinkSync,
  writeFileSync,
} from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { afterEach, beforeEach, expect, it } from "vite-plus/test";

// A checkout with only this command. The script finds .tmp from its own place, so a copy of it can
// never reach the real one.
let checkout: string;
let temporary: string;
let kept: string;

beforeEach(() => {
  checkout = mkdtempSync(join(tmpdir(), "lights-out-clean-"));
  temporary = join(checkout, ".tmp");
  kept = join(checkout, "kept");
  mkdirSync(join(checkout, "scripts"));
  for (const name of ["clean.ts", "programs.ts", "settings.ts"]) {
    copyFileSync(join(import.meta.dirname, name), join(checkout, "scripts", name));
  }
  mkdirSync(kept);
  writeFileSync(join(kept, "work.txt"), "work");
});
afterEach(() => rmSync(checkout, { recursive: true, force: true }));

const clean = (...args: string[]) =>
  spawnSync(process.execPath, [join(checkout, "scripts/clean.ts"), ...args], {
    // Another folder than the checkout, because the place it is started from does not matter.
    cwd: kept,
    encoding: "utf8",
  });

function fill(): void {
  mkdirSync(join(temporary, "screenshots/old"), { recursive: true });
  writeFileSync(join(temporary, "screenshots/old/page.png"), "");
  writeFileSync(join(temporary, ".hidden"), "");
}

const expectKept = () => expect(readFileSync(join(kept, "work.txt"), "utf8")).toBe("work");

it("empties .tmp and nothing else, and says so in one line", () => {
  fill();

  const { status, stdout, stderr } = clean();

  expect(status, stderr).toBe(0);
  expect(stdout).toBe("Emptied .tmp. Deleted from it: 2.\n");
  expect(readdirSync(temporary)).toEqual([]);
  expect(readdirSync(checkout).toSorted()).toEqual([".tmp", "kept", "scripts"]);
  expectKept();
});

it("does nothing when there is no .tmp", () => {
  const { status, stdout, stderr } = clean();

  expect(status, stderr).toBe(0);
  expect(stdout).toBe("There is no .tmp to empty.\n");
  expect(existsSync(temporary)).toBe(false);
});

it.each(["../kept", ".tmp", "--force", ""])("refuses the argument %j", (argument) => {
  fill();

  const { status, stderr } = clean(argument);

  expect(status).toBe(1);
  expect(stderr).toBe("Nothing was deleted. This command takes no arguments: vp run clean\n");
  expect(readdirSync(temporary)).toHaveLength(2);
  expectKept();
});

// Windows makes a junction, which needs no special rights. Other systems make a symbolic link.
it("refuses when .tmp is a link", () => {
  symlinkSync(kept, temporary, "junction");

  const { status, stderr } = clean();

  expect(status).toBe(1);
  expect(stderr).toBe("Nothing was deleted, because .tmp is a link or a file and not a folder.\n");
  expect(existsSync(temporary)).toBe(true);
  expectKept();
});

it("removes links inside .tmp, but not what they point to", () => {
  fill();
  symlinkSync(kept, join(temporary, "link"), "junction");
  symlinkSync(kept, join(temporary, "screenshots/old/link"), "junction");
  symlinkSync(join(checkout, "missing"), join(temporary, "broken"), "junction");

  const { status, stderr } = clean();

  expect(status, stderr).toBe(0);
  expect(readdirSync(temporary)).toEqual([]);
  expectKept();
});
