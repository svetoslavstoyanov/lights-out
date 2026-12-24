// The local services from compose.yaml.
import { run } from "./programs.ts";
import { root } from "./settings.ts";
import { readCommand } from "./tools.ts";

export function requireDocker(): void {
  if (readCommand("docker ps --quiet") === undefined) {
    throw new Error("Docker is not running, or you may not use it. Start Docker and try again.");
  }
}

// Named here, because Compose prefers COMPOSE_PROJECT_NAME and COMPOSE_FILE to the file itself.
export const projectArguments = (settings: NodeJS.ProcessEnv) => [
  "compose",
  "--project-name",
  settings.INSTANCE_NAME!,
  "--file",
  "compose.yaml",
];

/** Runs Docker Compose on the services of this checkout. */
export const compose = (settings: NodeJS.ProcessEnv, ...args: string[]) =>
  run("docker", [...projectArguments(settings), ...args], { cwd: root, env: settings });
