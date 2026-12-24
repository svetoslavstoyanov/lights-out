// The commands for database changes: vp run db:add <Name>, db:apply and db:reset [--yes]
import { join } from "node:path";
import { createInterface } from "node:readline/promises";
import { run, runCommand } from "./programs.ts";
import { compose, requireDocker } from "./services.ts";
import { loadAppSettings, root } from "./settings.ts";

export const isYes = (answer: string) => /^y(es)?$/i.test(answer.trim());

export const quoteIdentifier = (name: string) => `"${name.replaceAll('"', '""')}"`;

/**
 * Runs EF Core's tool on the API. It uses the release build, because Windows does not let it
 * replace the files of the development build while the API runs from them.
 */
function runEf(settings: NodeJS.ProcessEnv, ...args: string[]): Promise<void> {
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
export const applyChanges = (settings: NodeJS.ProcessEnv) => runEf(settings, "database", "update");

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

async function reset(settings: NodeJS.ProcessEnv, sure: boolean): Promise<void> {
  const name = settings.POSTGRES_DB!;
  if (!sure && !(await confirm(`Delete everything in the database ${name}? (y/N) `))) {
    throw new Error("Nothing was changed.");
  }
  await startDatabase(settings);
  // FORCE closes the connections of the API, which may be running.
  const drop = `DROP DATABASE IF EXISTS ${quoteIdentifier(name)} WITH (FORCE)`;
  const psql = ["psql", `--username=${settings.POSTGRES_USER}`, "--dbname=postgres"];
  await compose(settings, "exec", "-T", "postgres", ...psql, `--command=${drop}`);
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
