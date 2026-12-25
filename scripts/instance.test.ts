import { execFileSync } from "node:child_process";
import { mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { createServer } from "node:net";
import { networkInterfaces, tmpdir } from "node:os";
import { join } from "node:path";
import { parseEnv } from "node:util";
import { afterEach, beforeEach, describe, expect, it } from "vite-plus/test";
import { isPortFree, isPortTaken, writeInstanceFile } from "./instance.ts";
import { portNames } from "./settings.ts";

const mainPorts = [5173, 5080, 54320, 10250, 8025, 5174, 5081, 54321, 5175];

let directory: string;
let main: string;

const allFree = async () => true;

function git(cwd: string, ...args: string[]): void {
  const config = ["user.name=Test", "user.email=test@localhost", "commit.gpgsign=false"];
  execFileSync("git", [...config.flatMap((one) => ["-c", one]), ...args], { cwd, stdio: "pipe" });
}

function makeRepository(name: string): string {
  const path = join(directory, name);
  mkdirSync(path);
  git(path, "init", "--quiet");
  git(path, "commit", "--quiet", "--allow-empty", "--message", "first");
  return path;
}

function addWorktree(name: string): string {
  const path = join(directory, name);
  git(main, "worktree", "add", "--quiet", "-b", name, path);
  return path;
}

const instanceFile = (root: string) => join(root, ".instance.env");
const read = (root: string) => parseEnv(readFileSync(instanceFile(root), "utf8"));
const ports = (root: string) => portNames.map((name) => Number(read(root)[name]));
const block = (base: number) => portNames.map((_, offset) => base + offset);

function expectWorktreeBlock(root: string): void {
  const [base] = ports(root);
  expect(base % 10).toBe(0);
  expect(base).toBeGreaterThanOrEqual(20000);
  expect(base).toBeLessThanOrEqual(29990);
  expect(ports(root)).toEqual(block(base));
}

beforeEach(() => {
  directory = mkdtempSync(join(tmpdir(), "lights-out-instance-"));
  main = makeRepository("main");
});

afterEach(() => rmSync(directory, { recursive: true, force: true, maxRetries: 3 }));

describe("names", () => {
  it("makes both names from the same 8 characters", async () => {
    await writeInstanceFile(main, {}, allFree);

    const { INSTANCE_NAME, POSTGRES_DB } = read(main);
    expect(INSTANCE_NAME).toMatch(/^lights-out-[a-z0-9]{8}$/);
    expect(POSTGRES_DB).toBe(INSTANCE_NAME!.replace("lights-out-", "lights_out_"));
  });

  it("gives a second clone and a worktree their own names", async () => {
    const copies = [main, makeRepository("second"), addWorktree("worktree")];
    for (const copy of copies) await writeInstanceFile(copy, {}, allFree);

    expect(new Set(copies.map((copy) => read(copy).INSTANCE_NAME)).size).toBe(3);
  });
});

describe("ports", () => {
  it("gives the main checkout and a second clone the fixed ports", async () => {
    const second = makeRepository("second");
    await writeInstanceFile(main, {}, allFree);
    await writeInstanceFile(second, {}, allFree);

    expect(ports(main)).toEqual(mainPorts);
    expect(ports(second)).toEqual(mainPorts);
  });

  it("gives the main checkout a block when one of its ports is in use", async () => {
    await writeInstanceFile(main, {}, async (port) => port !== 5081);

    expectWorktreeBlock(main);
  });

  it("gives a worktree a block", async () => {
    const worktree = addWorktree("worktree");
    await writeInstanceFile(worktree, {}, allFree);

    expectWorktreeBlock(worktree);
  });

  it("skips a block with a port in use", async () => {
    const worktree = addWorktree("worktree");
    await writeInstanceFile(worktree, {}, allFree);
    const [first] = ports(worktree);
    rmSync(instanceFile(worktree));

    await writeInstanceFile(worktree, {}, async (port) => port !== first + 8);

    expectWorktreeBlock(worktree);
    expect(ports(worktree)[0]).not.toBe(first);
  });

  it("skips a block that another worktree has, also when that one is stopped", async () => {
    const worktree = addWorktree("worktree");
    const other = addWorktree("other");
    await writeInstanceFile(worktree, {}, allFree);
    const [first] = ports(worktree);
    rmSync(instanceFile(worktree));
    writeFileSync(instanceFile(other), `WEB_PORT=${first}\n`);

    await writeInstanceFile(worktree, {}, allFree);

    expectWorktreeBlock(worktree);
    expect(ports(worktree)[0]).not.toBe(first);
  });

  it("stops when no block is free", async () => {
    const worktree = addWorktree("worktree");

    await expect(writeInstanceFile(worktree, {}, async () => false)).rejects.toThrow(
      "No free block of ports",
    );
  });

  it("uses INSTANCE_PORT_BASE in any checkout", async () => {
    const worktree = addWorktree("worktree");
    await writeInstanceFile(main, { INSTANCE_PORT_BASE: "10000" }, allFree);
    await writeInstanceFile(worktree, { INSTANCE_PORT_BASE: "29990" }, allFree);

    expect(ports(main)).toEqual(block(10000));
    expect(ports(worktree)).toEqual(block(29990));
  });

  it.each(["9990", "30000", "20005", "hidden"])("refuses INSTANCE_PORT_BASE=%s", async (value) => {
    const written = writeInstanceFile(main, { INSTANCE_PORT_BASE: value }, allFree);

    await expect(written).rejects.toThrow(
      "INSTANCE_PORT_BASE must be a multiple of 10 from 10000 to 29990.",
    );
    expect(() => read(main)).toThrow("ENOENT");
  });
});

it("keeps an existing file", async () => {
  writeFileSync(instanceFile(main), "WEB_PORT=1234\n");

  await writeInstanceFile(main, { INSTANCE_PORT_BASE: "10000" }, allFree);

  expect(readFileSync(instanceFile(main), "utf8")).toBe("WEB_PORT=1234\n");
});

/** Takes a free port of an address. */
async function occupy(host: string): Promise<{ port: number; release(): Promise<void> }> {
  const server = createServer();
  const port = await new Promise<number>((done) => {
    server.listen(0, host, () => done((server.address() as { port: number }).port));
  });
  return { port, release: () => new Promise((done) => server.close(() => done())) };
}

const hasIPv6 = Object.values(networkInterfaces())
  .flat()
  .some((one) => one?.address === "::1");

describe("a port in use", () => {
  it("is seen on 127.0.0.1", async () => {
    const { port, release } = await occupy("127.0.0.1");
    expect(await isPortFree(port)).toBe(false);

    await release();

    expect(await isPortFree(port)).toBe(true);
  });

  it.runIf(hasIPv6)("is seen on ::1, which localhost may also mean", async () => {
    const { port, release } = await occupy("::1");
    expect(await isPortFree(port)).toBe(false);

    await release();

    expect(await isPortFree(port)).toBe(true);
  });

  it("is not seen on an address that this computer does not have", async () => {
    // Reserved for documentation, so it fails like ::1 on a computer without IPv6.
    expect(await isPortTaken(5173, "2001:db8::1")).toBe(false);
  });
});
