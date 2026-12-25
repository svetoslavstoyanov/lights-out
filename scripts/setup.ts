// Installs everything: node scripts/setup.ts
// It runs before any package is installed, so it uses only Node's own modules. Running it again is
// safe, and it never changes an existing settings file.
import { spawnSync } from "node:child_process";
import { constants, copyFileSync, existsSync } from "node:fs";
import { join } from "node:path";
import { writeInstanceFile } from "./instance.ts";
import { findToolProblems, readCommand } from "./tools.ts";

const root = join(import.meta.dirname, "..");
const api = join(root, "apps/api");

// Each step installs the locked versions only.
const steps = [
  { command: "pnpm install --frozen-lockfile", cwd: root },
  { command: "dotnet restore --locked-mode", cwd: api },
  { command: "dotnet tool restore", cwd: api },
  { command: "pnpm exec playwright install chromium", cwd: join(root, "tests/e2e") },
];

async function setUp(): Promise<void> {
  const problems = findToolProblems();
  if (problems.length > 0) throw new Error(problems.join("\n"));
  // Only agents and pull requests need it.
  if (!readCommand("gh --version")) console.warn("The GitHub CLI (gh) was not found. Optional.");

  if (!existsSync(join(root, ".env"))) {
    copyFileSync(join(root, ".env.example"), join(root, ".env"), constants.COPYFILE_EXCL);
  }
  await writeInstanceFile(root, process.env);

  for (const { command, cwd } of steps) {
    console.log(`\n$ ${command}`);
    // In a shell, because pnpm is a script file on Windows.
    const { status } = spawnSync(command, { cwd, shell: true, stdio: "inherit" });
    if (status !== 0) throw new Error(`Setup stopped, because this failed: ${command}`);
  }
  console.log("\nSetup is complete. Start everything with: vp run start");
}

try {
  await setUp();
} catch (error) {
  console.error((error as Error).message);
  process.exitCode = 1;
}
