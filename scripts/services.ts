// The local services from compose.yaml. To stop them and keep their data: vp run stop
import { spawnSync } from "node:child_process";
import { run, runCommand } from "./programs.ts";
import { loadAppSettings, root } from "./settings.ts";
import { readCommand } from "./tools.ts";

export function requireDocker(): void {
  if (readCommand("docker ps --quiet") === undefined) {
    throw new Error("Docker is not running, or you may not use it. Start Docker and try again.");
  }
}

// Named here, because Compose prefers COMPOSE_PROJECT_NAME and COMPOSE_FILE to the file itself.
const projectArguments = (settings: NodeJS.ProcessEnv) => [
  "compose",
  "--project-name",
  settings.INSTANCE_NAME!,
  "--file",
  "compose.yaml",
];

/** Runs Docker Compose on the services of this checkout. */
export const compose = (settings: NodeJS.ProcessEnv, ...args: string[]) =>
  run("docker", [...projectArguments(settings), ...args], { cwd: root, env: settings });

/** Stops the services and keeps their data. It also works while the command itself is ending. */
export function stopServices(settings: NodeJS.ProcessEnv): void {
  const args = [...projectArguments(settings), "stop"];
  spawnSync("docker", args, { cwd: root, env: settings, stdio: "inherit" });
}

/** The ports in what `docker compose ps --format json` prints, one service on each line. */
export function parsePublishedPorts(output: string): Set<number> {
  const services = output.split("\n").filter(Boolean);
  return new Set(
    services.flatMap((line) =>
      (JSON.parse(line).Publishers ?? []).map(
        (one: { PublishedPort: number }) => one.PublishedPort,
      ),
    ),
  );
}

/** The ports that running services of this checkout have. */
export function readPublishedPorts(settings: NodeJS.ProcessEnv): Set<number> {
  const args = [...projectArguments(settings), "ps", "--format", "json"];
  const { stdout } = spawnSync("docker", args, { cwd: root, env: settings, encoding: "utf8" });
  return parsePublishedPorts(stdout);
}

if (import.meta.main) {
  await runCommand(async () => {
    const settings = loadAppSettings();
    requireDocker();
    await compose(settings, "stop");
  });
}
