// The lock that lets only two app stacks run at once on a computer (support/app.ts). Tests of two
// test runs wait for each other there, so a wait must neither use up a test's time nor be silent.
// These tests take locks of their own, so they never wait for another test.
import { expect, test } from "@playwright/test";
import { reserveStacks } from "../support/app.ts";
import { tryLock } from "../support/lock.ts";

/** Takes both places, as two other tests would, and returns how to give them up. */
function occupy(name: string): () => void {
  const held = [0, 1].map((slot) => tryLock(`${name}-${slot}`));
  return () => held.forEach((release) => release?.());
}

test("waiting for another test's app stack does not use up the time limit", async () => {
  const name = `qa-wait-${process.pid}`;
  const release = occupy(name);
  test.setTimeout(5_000);
  const timer = setTimeout(release, 9_000);
  try {
    const stacks = await reserveStacks(1, { name });
    stacks.release();
  } finally {
    clearTimeout(timer);
    release();
  }
});

test("a wait that is too long fails and says what it waited for, and who has it", async () => {
  const name = `qa-long-${process.pid}`;
  const release = occupy(name);
  test.setTimeout(30_000);
  try {
    await expect(reserveStacks(1, { name, maximumWait: 3_000 })).rejects.toThrow(
      new RegExp(`app stack.*${name}-0.*process ${process.pid}`, "s"),
    );
  } finally {
    release();
  }
});
