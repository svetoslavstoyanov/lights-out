import { mkdirSync, readFileSync, rmSync, statSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";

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

/** Takes the lock and returns how to release it, or nothing when another process has it. */
export function tryLock(name: string): (() => void) | undefined {
  mkdirSync(root, { recursive: true });
  const lock = join(root, name);
  const release = () => rmSync(lock, { recursive: true, force: true });
  try {
    mkdirSync(lock);
  } catch (error) {
    if ((error as NodeJS.ErrnoException).code !== "EEXIST") throw error;
    if (isAbandoned(lock)) release();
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
