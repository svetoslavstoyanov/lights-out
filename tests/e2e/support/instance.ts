import { execFileSync } from "node:child_process";
import { existsSync, readFileSync, writeFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { cleanEnvironment, repositoryRoot } from "./commands.ts";

/** The value in a settings file, or nothing when the file or the setting is missing. */
export function readSetting(file: string, name: string): string | undefined {
  if (!existsSync(file)) return undefined;
  return readFileSync(file, "utf8").match(new RegExp(`^${name}=["']?([^"'\\r\\n]*)`, "m"))?.[1];
}

/** A value from the clone's `.instance.env`, which setup writes. */
export function instanceSetting(clone: string, name: string): string {
  const value = readSetting(join(clone, ".instance.env"), name);
  if (!value) throw new Error(`${name} is not in the clone's .instance.env`);
  return value;
}

export const port = (clone: string, name: string) => Number(instanceSetting(clone, name));

/** Changes, adds or (with no value) removes a setting. Returns how to put the file back. */
export function changeSetting(file: string, name: string, value: string | undefined): () => void {
  const before = readFileSync(file, "utf8");
  const others = before
    .split("\n")
    .filter((line) => !line.startsWith(`${name}=`))
    .join("\n")
    .replace(/\n*$/, "\n");
  writeFileSync(file, value === undefined ? others : `${others}${name}="${value}"\n`);
  return () => writeFileSync(file, before);
}

export const portSettings = [
  "WEB_PORT",
  "API_PORT",
  "POSTGRES_PORT",
  "SMTP_PORT",
  "MAIL_WEB_PORT",
  "TEST_WEB_PORT",
  "TEST_API_PORT",
  "TEST_POSTGRES_PORT",
  "TEST_OFFLINE_WEB_PORT",
];

/** The clone's Compose project name, which must not be this checkout's. */
export function instanceName(clone: string): string {
  const name = instanceSetting(clone, "INSTANCE_NAME");
  const own = readSetting(join(repositoryRoot, ".instance.env"), "INSTANCE_NAME");
  if (!/^lights-out-[a-z0-9]{8}$/.test(name) || name === own) {
    throw new Error(`INSTANCE_NAME of the clone is not its own: ${name}`);
  }
  return name;
}

export function docker(...args: string[]): string {
  return execFileSync("docker", args, {
    env: cleanEnvironment(),
    encoding: "utf8",
    stdio: "pipe",
    timeout: 2 * 60_000,
  });
}

const words = (output: string) => output.split(/\s+/).filter(Boolean);

const label = (project: string) => `label=com.docker.compose.project=${project}`;

/** The running containers of a Compose project. */
export function containers(project: string): { id: string; image: string }[] {
  return docker("ps", "--filter", label(project), "--format", "{{.ID}} {{.Image}}")
    .split("\n")
    .filter(Boolean)
    .map((line) => {
      const [id, image] = line.split(" ");
      return { id, image };
    });
}

export function container(project: string, image: string): string {
  const found = containers(project).find((one) => one.image.includes(image));
  if (!found) throw new Error(`No running ${image} container in the Compose project ${project}`);
  return found.id;
}

/**
 * Removes the containers, networks and data of one Compose project of a clone: the development
 * one, or with `test` the one of the browser tests. The next start makes a new, empty database.
 */
export function removeProject(clone: string, kind: "development" | "test"): void {
  const name = instanceName(clone);
  const project = kind === "test" ? `${name}-test` : name;
  // Run outside the clone, so that only the project name chooses what is removed.
  execFileSync("docker", ["compose", "--project-name", project, "down", "--remove-orphans"], {
    cwd: dirname(clone),
    env: cleanEnvironment(),
    stdio: "pipe",
    timeout: 2 * 60_000,
  });
  const volumes = words(docker("volume", "ls", "--quiet", "--filter", label(project)));
  if (volumes.length > 0) docker("volume", "rm", ...volumes);
}

/**
 * Removes the containers, networks and data of one clone (or worktree): the development project
 * and the browser test project that have its own name. Nothing else is touched.
 */
export function removeServices(clone: string): void {
  // Setup never ran here, so nothing can have been started.
  if (!existsSync(join(clone, ".instance.env"))) return;
  removeProject(clone, "development");
  removeProject(clone, "test");
}
