// The commands for database changes: vp run db:add <Name>, db:apply and db:reset [--yes]
import { join } from "node:path";
import { createInterface } from "node:readline/promises";
import { run, runCommand } from "./programs.ts";
import { compose, readComposeErrors, removeVolume, requireDocker } from "./services.ts";
import { loadAppSettings, root } from "./settings.ts";

export const isYes = (answer: string) => /^y(es)?$/i.test(answer.trim());

/** Whether psql failed because of the name or the password. PostgreSQL does not say which. */
export const isLoginRefused = (errors: string) => errors.includes("password authentication failed");

/**
 * Fails when PostgreSQL does not accept the login. It keeps the one it was first started with, so
 * changing the settings is not enough. Any other problem is left to EF Core, which shows it.
 */
async function checkLogin(settings: NodeJS.ProcessEnv): Promise<void> {
  // Through the container's network name, because PostgreSQL trusts everyone on 127.0.0.1.
  const psql =
    'PGPASSWORD="$POSTGRES_PASSWORD" psql --host=postgres --username="$POSTGRES_USER" --dbname=postgres --command="SELECT 1"';
  const errors = await readComposeErrors(settings, "exec", "-T", "postgres", "sh", "-c", psql);
  // PostgreSQL's own message contains the name.
  if (isLoginRefused(errors)) {
    throw new Error(
      `The database does not accept POSTGRES_USER and POSTGRES_PASSWORD. It keeps the login it was first started with.
Put the old login back in .env, or make a new database with this command, which deletes the data: vp run db:reset`,
    );
  }
}

/**
 * Runs EF Core's tool on the API. It uses the release build, because Windows does not let it
 * replace the files of the development build while the API runs from them.
 */
export function runEf(settings: NodeJS.ProcessEnv, ...args: string[]): Promise<void> {
  return run(
    "dotnet",
    ["ef", ...args, "--project", "src/LightsOut.Api", "--configuration", "Release"],
    {
      cwd: join(root, "apps/api"),
      // EF Core reports the history table of a new database as a failure. Real errors end the tool.
      env: { ...settings, "Logging__LogLevel__Microsoft.EntityFrameworkCore": "None" },
    },
  );
}

/** Applies the database changes that the running PostgreSQL does not have yet. */
export async function applyChanges(settings: NodeJS.ProcessEnv): Promise<void> {
  await checkLogin(settings);
  await runEf(settings, "database", "update");
}

async function addChange(settings: NodeJS.ProcessEnv, name: string | undefined): Promise<void> {
  if (!name) throw new Error("Give the change a name: vp run db:add <Name>");
  await runEf(settings, "migrations", "add", name, "--output-dir", "Data/Migrations");
}

/** Asks on the terminal. The answer may also be piped, and no answer is a no. */
async function confirm(question: string): Promise<boolean> {
  const terminal = createInterface({ input: process.stdin, output: process.stdout });
  const closed = new Promise<string>((done) => terminal.once("close", () => done("")));
  try {
    return isYes(await Promise.race([terminal.question(question), closed]));
  } finally {
    terminal.close();
  }
}

/**
 * Deletes the database of the Compose project that `settings` name. It removes the whole storage,
 * because PostgreSQL keeps its login there too.
 */
export async function removeDatabase(settings: NodeJS.ProcessEnv): Promise<void> {
  await compose(settings, "rm", "--stop", "--force", "postgres");
  await removeVolume(settings, "postgres-data");
}

async function reset(settings: NodeJS.ProcessEnv, sure: boolean): Promise<void> {
  const name = settings.POSTGRES_DB!;
  if (!sure && !(await confirm(`Delete everything in the database ${name}? (y/N) `))) {
    throw new Error("Nothing was changed.");
  }
  requireDocker();
  await removeDatabase(settings);
  await startDatabase(settings);
  await applyChanges(settings);
}

async function startDatabase(settings: NodeJS.ProcessEnv): Promise<void> {
  requireDocker();
  await compose(settings, "up", "--detach", "--wait", "postgres");
}

if (import.meta.main) {
  await runCommand(async () => {
    const [action, argument] = process.argv.slice(2);
    const settings = loadAppSettings();
    if (action === "add") return addChange(settings, argument);
    if (action === "reset") return reset(settings, argument === "--yes");
    await startDatabase(settings);
    await applyChanges(settings);
  });
}
