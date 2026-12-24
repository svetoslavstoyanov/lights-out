// The programs that every developer installs. Setup and start check them.
import { spawnSync } from "node:child_process";
import { join } from "node:path";

const tools = [
  { name: "git", command: "git --version" },
  { name: "pnpm 12", command: "pnpm --version", version: /^12\./m },
  { name: "Vite+ (vp)", command: "vp --version" },
  { name: ".NET 10 SDK", command: "dotnet --list-sdks", version: /^10\./m },
  { name: "Docker", command: "docker --version" },
];

/** What a command prints, or nothing when it is missing or fails. */
export function readCommand(command: string): string | undefined {
  // In a shell, because pnpm and vp are script files on Windows.
  const { status, stdout } = spawnSync(command, {
    cwd: join(import.meta.dirname, ".."),
    shell: true,
    stdio: ["ignore", "pipe", "ignore"],
    encoding: "utf8",
  });
  return status === 0 ? stdout : undefined;
}

/** One line for each missing tool or wrong version. */
export function findToolProblems(
  nodeVersion = process.versions.node,
  read = readCommand,
): string[] {
  const problems = tools.flatMap(({ name, command, version }) => {
    const output = read(command);
    if (!output) return [`${name} is needed, but it was not found.`];
    if (version && !version.test(output)) {
      return [`${name} is needed, but this is another version.`];
    }
    return [];
  });
  if (nodeVersion.startsWith("26.")) return problems;
  return ["Node 26 is needed, but this is another version.", ...problems];
}
