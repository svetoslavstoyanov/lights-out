// Runs the API tests: vp run test:api [--test <part of a test name>]
// It prints the logs of failed tests only. Those of all tests: vp run test:api --output Detailed
import { spawnSync } from "node:child_process";
import { join } from "node:path";

export function toDotnetArguments(args: string[]): string[] {
  const index = args.indexOf("--test");
  if (index === -1) return args;

  const name = args[index + 1];
  if (!name) throw new Error("--test needs a test name");
  return args.toSpliced(index, 2, "--filter-method", `*${name}*`);
}

if (import.meta.main) {
  // A project without matching tests is fine (exit code 8), but one test must run in total.
  const { status, error } = spawnSync(
    "dotnet",
    [
      "test",
      "--ignore-exit-code",
      "8",
      "--minimum-expected-tests",
      "1",
      ...toDotnetArguments(process.argv.slice(2)),
    ],
    // The .NET SDK reads global.json from the working directory.
    { cwd: join(import.meta.dirname, "../apps/api"), stdio: "inherit" },
  );
  if (error) throw error;
  process.exitCode = status ?? 1;
}
