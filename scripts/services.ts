// The local services from compose.yaml. To stop them and keep their data: vp run stop
import { spawnSync } from "node:child_process";
import { text } from "node:stream/consumers";
import { run, runCommand, startProgram } from "./programs.ts";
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

// Compose would also read .env by itself. It treats a `$` there as the start of a variable, and
// prints what follows it in a warning. The settings already have every value.
const programOptions = (settings: NodeJS.ProcessEnv) => ({
  cwd: root,
  env: { ...settings, COMPOSE_DISABLE_ENV_FILE: "true" },
});

/** Runs Docker Compose on the services of this checkout. */
export const compose = (settings: NodeJS.ProcessEnv, ...args: string[]) =>
  run("docker", [...projectArguments(settings), ...args], programOptions(settings));

/** What a Compose command prints as errors. Nothing of it is shown, as it may hold settings. */
export async function readComposeErrors(
  settings: NodeJS.ProcessEnv,
  ...args: string[]
): Promise<string> {
  const program = startProgram("docker", [...projectArguments(settings), ...args], {
    ...programOptions(settings),
    stdio: ["ignore", "ignore", "pipe"],
  });
  return text(program.process.stderr!);
}

/** Deletes the data in one volume of this checkout. Nothing happens when there is none. */
export const removeVolume = (settings: NodeJS.ProcessEnv, volume: string) =>
  // Compose names a volume after its project, which only this checkout has.
  run("docker", ["volume", "rm", "--force", `${settings.INSTANCE_NAME}_${volume}`], {
    cwd: root,
    env: settings,
  });

/** Stops the services and keeps their data. It also works while the command itself is ending. */
export function stopServices(settings: NodeJS.ProcessEnv): void {
  const args = [...projectArguments(settings), "stop"];
  spawnSync("docker", args, { ...programOptions(settings), stdio: "inherit" });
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
  const { stdout } = spawnSync("docker", args, { ...programOptions(settings), encoding: "utf8" });
  return parsePublishedPorts(stdout);
}

/** Where a port of a running service can be reached, such as 127.0.0.1:32768. */
export function readAddress(settings: NodeJS.ProcessEnv, service: string, port: number): string {
  const args = [...projectArguments(settings), "port", service, String(port)];
  const { stdout } = spawnSync("docker", args, { ...programOptions(settings), encoding: "utf8" });
  if (!stdout?.trim()) throw new Error(`Docker does not say where ${service} can be reached.`);
  return stdout.trim();
}

if (import.meta.main) {
  await runCommand(async () => {
    const settings = loadAppSettings();
    requireDocker();
    await compose(settings, "stop");
  });
}
