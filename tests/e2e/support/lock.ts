import { mkdirSync, readFileSync, rmSync, statSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { DatabaseSync } from "node:sqlite";

// Locks between test processes, also between two test runs on one computer.
const root = join(tmpdir(), "lights-out-test-locks");

function isAbandoned(lock: string): boolean {
  try {
    process.kill(Number(readFileSync(join(lock, "owner"), "utf8")), 0);
    return false;
  } catch (error) {
    if ((error as NodeJS.ErrnoException).code === "ESRCH") return true;
    // The owner is writing its file now, unless the folder is old.
    try {
      return Date.now() - statSync(lock).mtimeMs > 60_000;
    } catch {
      return false;
    }
  }
}

// Only the holder of the guard removes an abandoned lock, so what it has just looked at cannot be
// replaced by a new lock before it removes it. The guard is SQLite's lock on a file, which the
// operating system frees when a process ends, so it is never left behind.
function removeIfAbandoned(lock: string): void {
  const guard = new DatabaseSync(join(root, "guard.sqlite"), { timeout: 60_000 });
  try {
    guard.exec("BEGIN EXCLUSIVE");
    if (isAbandoned(lock)) rmSync(lock, { recursive: true, force: true });
  } finally {
    guard.close();
  }
}

/** Takes the lock and returns how to release it, or nothing when another process has it. */
export function tryLock(name: string): (() => void) | undefined {
  mkdirSync(root, { recursive: true });
  const lock = join(root, name);
  const release = () => rmSync(lock, { recursive: true, force: true });
  try {
    mkdirSync(lock);
  } catch (error) {
    if ((error as NodeJS.ErrnoException).code !== "EEXIST") throw error;
    removeIfAbandoned(lock);
    return undefined;
  }
  writeFileSync(join(lock, "owner"), String(process.pid));
  return release;
}

/** Where the lock is and which process has it, for a message. */
export function describeLock(name: string): string {
  const lock = join(root, name);
  try {
    return `${lock}: process ${readFileSync(join(lock, "owner"), "utf8")}`;
  } catch {
    return `${lock}: free, or just being taken`;
  }
}
