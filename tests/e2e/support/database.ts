import { join } from "node:path";
import { docker, container, instanceName, instanceSetting, readSetting } from "./instance.ts";

/** The development database, or the one of the browser tests (the test mode). */
export type Kind = "development" | "test";

/** Runs SQL in one of the clone's databases, as a developer would with psql. */
export function sql(clone: string, statement: string, kind: Kind = "development"): string {
  const user = readSetting(join(clone, ".env"), "POSTGRES_USER");
  if (!user) throw new Error("POSTGRES_USER is not in the clone's .env");
  const name = instanceName(clone);
  return docker(
    "exec",
    container(kind === "test" ? `${name}-test` : name, "postgres"),
    "psql",
    `--username=${user}`,
    `--dbname=${instanceSetting(clone, "POSTGRES_DB")}`,
    "--set=ON_ERROR_STOP=1",
    "--no-align",
    "--tuples-only",
    `--command=${statement}`,
  ).trim();
}

/** A table made by hand, with one row. */
export function makeTable(clone: string, table: string, kind?: Kind): void {
  sql(clone, `CREATE TABLE ${table} (note text); INSERT INTO ${table} VALUES ('by hand')`, kind);
}

export const hasTable = (clone: string, table: string, kind?: Kind) =>
  sql(clone, `SELECT to_regclass('public.${table}') IS NOT NULL`, kind) === "t";

export const rows = (clone: string, table: string) => sql(clone, `SELECT note FROM ${table}`);
