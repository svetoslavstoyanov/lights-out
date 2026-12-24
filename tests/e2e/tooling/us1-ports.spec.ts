import { createServer } from "node:net";
import { expect } from "@playwright/test";
import { reserveStacks, stopServices } from "../support/app.ts";
import { start } from "../support/commands.ts";
import { port } from "../support/instance.ts";
import { test } from "../support/prepared.ts";

// The start command prints addresses on `localhost`, which a browser may look up as ::1. Many
// development servers listen only there, so such a port is in use too.

test("edge case: a WEB_PORT that another program has on localhost (::1) is named", async ({
  prepared,
}) => {
  test.setTimeout(10 * 60_000);
  const taken = port(prepared.path, "WEB_PORT");
  const other = createServer((socket) => socket.destroy());
  await new Promise<void>((done, failed) => other.once("error", failed).listen(taken, "::1", done));

  const stacks = await reserveStacks();
  const program = start(prepared.path, "vp", ["run", "start"], { env: prepared.env });
  try {
    // It either refuses, as it should, or says that it runs.
    await expect
      .poll(() => !program.running() || program.output().includes("Everything is running"), {
        timeout: 3 * 60_000,
      })
      .toBe(true);

    expect(program.output(), "the start command went on").not.toContain("Everything is running");
    expect(await program.ended, program.output()).not.toBe(0);
    for (const pattern of [new RegExp(`\\b${taken}\\b`), /\bWEB_PORT\b/, /\.instance\.env\b/]) {
      expect(program.output()).toMatch(pattern);
    }
  } finally {
    await program.stop();
    other.close();
    await stopServices(prepared.path);
    stacks.release();
  }
});
