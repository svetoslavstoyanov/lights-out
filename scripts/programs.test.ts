import { spawn, spawnSync } from "node:child_process";
import { text } from "node:stream/consumers";
import { expect, it } from "vite-plus/test";
import { run, startProgram } from "./programs.ts";

const node = process.execPath;
const options = { cwd: import.meta.dirname, env: process.env };

const isRunning = (pid: number) => {
  try {
    process.kill(pid, 0);
    return true;
  } catch {
    return false;
  }
};

it("runs a program to its end", async () => {
  await expect(run(node, ["-e", ""], options)).resolves.toBeUndefined();
});

it("fails when the program fails or does not exist, naming only the program", async () => {
  await expect(run(node, ["-e", "process.exit(3)", "secret"], options)).rejects.toThrow(
    `This failed: ${node}`,
  );
  await expect(run("no-such-program", ["secret"], options)).rejects.toThrow(
    "This failed: no-such-program",
  );
});

it("stops a program that ignores Ctrl+C, and what it started", async () => {
  const stubborn = 'process.on("SIGINT", () => {}); setInterval(() => {}, 1000);';
  const parent = `const { spawn } = require("node:child_process");
    const child = spawn(process.execPath, ["-e", ${JSON.stringify(stubborn)}]);
    ${stubborn}
    child.once("spawn", () => setTimeout(() => process.send(child.pid), 300));`;
  const program = startProgram(node, ["-e", parent], {
    ...options,
    stdio: ["ignore", "ignore", "ignore", "ipc"],
  });
  const child = await new Promise<number>((done) =>
    program.process.once("message", (id) => done(id as number)),
  );
  expect(isRunning(child)).toBe(true);

  await program.stop(200);

  expect(isRunning(program.process.pid!)).toBe(false);
  await expect.poll(() => isRunning(child)).toBe(false);
});

// Windows has no polite way to end another program.
const onUnix = it.skipIf(process.platform === "win32");

onUnix("gives a program the time to end that its options name", async () => {
  const slow =
    'process.on("SIGINT", () => setTimeout(() => process.exit(7), 300)); process.send(1);';
  const start = async (grace: number) => {
    const program = startProgram(node, ["-e", `${slow} setInterval(() => {}, 1000);`], {
      ...options,
      stdio: ["ignore", "ignore", "ignore", "ipc"],
      grace,
    });
    await new Promise((done) => program.process.once("message", done));
    return program;
  };
  const patient = await start(5000);
  const impatient = await start(50);

  await Promise.all([patient.stop(), impatient.stop()]);

  expect(await patient.ended).toBe(7);
  // Ended by force, so it has no exit code.
  expect(await impatient.ended).toBeNull();
});

it("ends a command that fails with its message and exit code 1", () => {
  const module = JSON.stringify(new URL("./programs.ts", import.meta.url).href);
  const { status, stderr } = spawnSync(
    node,
    [
      "--input-type=module",
      "-e",
      `import { runCommand } from ${module}; await runCommand(async () => { throw new Error("What to do"); });`,
    ],
    { encoding: "utf8" },
  );

  expect(status).toBe(1);
  expect(stderr).toBe("What to do\n");
});

onUnix("reports no problem when Ctrl+C also ended a check that it waits for", async () => {
  const module = JSON.stringify(new URL("./programs.ts", import.meta.url).href);
  const check = 'console.log("checking"); setInterval(() => {}, 1000);';
  const command = `import { spawnSync } from "node:child_process";
      import { runCommand } from ${module};
      await runCommand(async () => {
        const { status } = spawnSync(process.execPath, ["-e", ${JSON.stringify(check)}], { stdio: "inherit" });
        if (status !== 0) throw new Error("A tool was not found.");
      });`;
  const program = spawn(node, ["--input-type=module", "-e", command], { detached: true });
  const errors = text(program.stderr);
  const ended = new Promise((done) => program.once("exit", done));
  await new Promise((done) => program.stdout.once("data", done));

  // To the whole group, as a terminal does.
  process.kill(-program.pid!, "SIGINT");

  expect(await ended).toBe(130);
  expect(await errors).toBe("");
});
