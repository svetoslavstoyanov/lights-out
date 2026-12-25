// Chooses the ports and names of this checkout, so that several copies can run at once. The rules
// are in specs/001-project-setup/contracts/configuration.md.
import { execFileSync } from "node:child_process";
import { createHash } from "node:crypto";
import { existsSync, readFileSync, realpathSync, writeFileSync } from "node:fs";
import { createServer } from "node:net";
import { join } from "node:path";
import { parseEnv } from "node:util";
import { portNames } from "./settings.ts";

// Easy to remember, and in the order of `portNames`.
const mainPorts = [5173, 5080, 54320, 10250, 8025, 5174, 5081, 54321, 5175];

const firstBase = 20000;
const blocks = 1000;

const blockAt = (base: number) => portNames.map((_, offset) => base + offset);

// What listening on ::1 fails with on a computer without IPv6.
const noSuchAddress = ["EADDRNOTAVAIL", "EAFNOSUPPORT"];

/** Whether this port cannot be used on an address, and the computer has that address. */
export function isPortTaken(port: number, host: string): Promise<boolean> {
  return new Promise((done) => {
    const server = createServer()
      .once("error", ({ code }: NodeJS.ErrnoException) => done(!noSuchAddress.includes(code!)))
      .listen(port, host, () => server.close(() => done(false)));
  });
}

/** Whether no program has this port. A browser may look up `localhost` as either address. */
export async function isPortFree(port: number): Promise<boolean> {
  return !(await isPortTaken(port, "127.0.0.1")) && !(await isPortTaken(port, "::1"));
}

/** The folders of this repository's checkouts. The main checkout is the first. */
function listCheckouts(root: string): string[] {
  const output = execFileSync("git", ["worktree", "list", "--porcelain"], {
    cwd: root,
    encoding: "utf8",
  });
  return (
    output
      .split(/\r?\n/)
      .filter((line) => line.startsWith("worktree "))
      .map((line) => line.slice("worktree ".length))
      // Git also lists checkouts whose folder is gone.
      .map((path) => (existsSync(path) ? realpathSync.native(path) : path))
  );
}

/** The first port of a checkout, or nothing when it is not set up. */
function readBase(checkout: string): number | undefined {
  const file = join(checkout, ".instance.env");
  return existsSync(file) ? Number(parseEnv(readFileSync(file, "utf8")).WEB_PORT) : undefined;
}

async function choosePorts(
  root: string,
  hash: Buffer,
  wanted: string | undefined,
  isFree: typeof isPortFree,
): Promise<number[]> {
  if (wanted) {
    const base = Number(wanted);
    if (!/^\d+$/.test(wanted) || base % 10 !== 0 || base < 10000 || base > 29990) {
      throw new Error("INSTANCE_PORT_BASE must be a multiple of 10 from 10000 to 29990.");
    }
    // Taken as it is. When one of its ports is in use, the start command names it.
    return blockAt(base);
  }

  const areFree = async (ports: number[]) => (await Promise.all(ports.map(isFree))).every(Boolean);
  const [main, ...worktrees] = listCheckouts(root);
  if (root === main && (await areFree(mainPorts))) return mainPorts;

  const taken = new Set([main, ...worktrees].map(readBase));
  const start = hash.readUInt32BE() % blocks;
  for (let step = 0; step < blocks; step++) {
    const base = firstBase + 10 * ((start + step) % blocks);
    if (!taken.has(base) && (await areFree(blockAt(base)))) return blockAt(base);
  }
  throw new Error(`No free block of ports from ${firstBase} to ${firstBase + 10 * blocks - 1}.`);
}

/** Writes `.instance.env` with the ports and names of this checkout, unless it is there. */
export async function writeInstanceFile(
  root: string,
  env: NodeJS.ProcessEnv,
  isFree = isPortFree,
): Promise<void> {
  const file = join(root, ".instance.env");
  if (existsSync(file)) return;

  // The path makes the names, so two copies never share containers or data.
  const path = realpathSync.native(root);
  const hash = createHash("sha256").update(path).digest();
  const id = hash.toString("hex").slice(0, 8);
  const ports = await choosePorts(path, hash, env.INSTANCE_PORT_BASE, isFree);
  const lines = [
    "# Ports and names of this checkout, written once by scripts/setup.ts. Each port may be changed.",
    `INSTANCE_NAME=lights-out-${id}`,
    `POSTGRES_DB=lights_out_${id}`,
    ...portNames.map((name, index) => `${name}=${ports[index]}`),
  ];
  writeFileSync(file, `${lines.join("\n")}\n`, { flag: "wx" });
}
