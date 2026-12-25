import { execFileSync } from "node:child_process";
import { connect, createServer, type Server } from "node:net";
import { tryLock } from "./lock.ts";

// Tests take their ports from 10000 to 19999. Checkouts that people use have other ports.
const firstBase = 10000;
const blocks = 1000;

const probe = `
const net = require("node:net");
const base = Number(process.argv[1]);
let taken = false;
let waiting = 10;
for (let port = base; port < base + 10; port++) {
  const done = () => --waiting || process.exit(taken ? 1 : 0);
  const server = net.createServer()
    .once("error", () => { taken = true; done(); })
    .listen(port, "127.0.0.1", () => server.close(done));
}`;

/** A block of ten free ports that no other test has. `release` gives it back. */
export function reservePortBase(): { base: number; release(): void } {
  for (let attempt = 0; attempt < 100; attempt++) {
    const base = firstBase + 10 * Math.floor(Math.random() * blocks);
    const release = tryLock(`ports-${base}`);
    if (!release) continue;
    try {
      execFileSync(process.execPath, ["-e", probe, String(base)], { stdio: "ignore" });
      return { base, release };
    } catch {
      release();
    }
  }
  throw new Error("No free block of ports");
}

/** Whether a program listens on this port of 127.0.0.1. */
export function isListening(port: number): Promise<boolean> {
  return new Promise((done) => {
    const socket = connect({ port, host: "127.0.0.1" })
      .once("connect", () => done(true))
      .once("error", () => done(false))
      .once("close", () => done(false));
    socket.setTimeout(2000, () => socket.destroy());
    socket.once("connect", () => socket.destroy());
  });
}

/** Takes a port, as another program would. */
export function occupy(port: number): Promise<Server> {
  return new Promise((done, failed) => {
    const server = createServer((socket) => socket.destroy())
      .once("error", failed)
      .listen(port, "127.0.0.1", () => done(server));
  });
}
