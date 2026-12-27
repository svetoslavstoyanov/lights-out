// The one exception of the secret check (.gitleaks.toml), tried with the real Gitleaks.
// It needs Docker, so it is not a unit test (*.test.ts): `vp run verify:secrets` runs it.
import assert from "node:assert/strict";
import { execFileSync, spawnSync } from "node:child_process";
import { mkdtempSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { test } from "node:test";
import { secretSearch } from "./verify.ts";

const allowed = "1q2w3e4r5t6y";
// Made up, and joined at run time, so that the check does not find them in this file.
const extra = ["Zk8", "Vm3"].join("");
const other = ["h7Rk2mQz", "9LxTb4Wn"].join("");

/** Commits one file for each value to a new repository, and runs the secret check on it. */
function search(values: Record<string, string>): { status: number | null; files: string[] } {
  const folder = mkdtempSync(join(tmpdir(), "lights-out-secrets-"));
  // Without the variables of a Git hook, which would point at this repository instead.
  const env = Object.fromEntries(
    Object.entries(process.env).filter(([name]) => !name.startsWith("GIT_")),
  );
  const git = (...args: string[]) => execFileSync("git", args, { cwd: folder, env });
  try {
    git("init", "--quiet");
    for (const [file, value] of Object.entries(values)) {
      writeFileSync(join(folder, file), `const password = "${value}";\n`);
    }
    git("add", "--all");
    const author = ["-c", "user.name=Check", "-c", "user.email=check@example.invalid"];
    git(...author, "-c", "commit.gpgsign=false", "commit", "--quiet", "--no-verify", "-m", "keys");
    const { status, stdout, stderr } = spawnSync("docker", secretSearch(folder), {
      env,
      encoding: "utf8",
    });
    assert.ok(status === 0 || status === 1, `Gitleaks did not run:\n${stderr}`);
    const files = [...stdout.matchAll(/^File:\s+(\S+)/gm)].map(([, file]) => file!);
    return { status, files: files.toSorted() };
  } finally {
    rmSync(folder, { recursive: true, force: true });
  }
}

test("the common password of the browser tests passes", () => {
  assert.deepEqual(search({ "allowed.ts": allowed }), { status: 0, files: [] });
});

test("another key, and a longer value with the password in it, are still found", () => {
  const values = {
    "allowed.ts": allowed,
    "other.ts": other,
    "longer-at-the-end.ts": allowed + extra,
    "longer-at-the-start.ts": extra + allowed,
  };

  assert.deepEqual(search(values), {
    status: 1,
    files: ["longer-at-the-end.ts", "longer-at-the-start.ts", "other.ts"],
  });
});
