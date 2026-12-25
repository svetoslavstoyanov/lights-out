import { expect, test } from "@playwright/test";
import { cleanEnvironment, execute, repositoryRoot } from "../support/commands.ts";

// The tests of the commands search what a command printed, and the first part of `verify` prints at
// the start of a long output.

test("the first and the last line of a long output are both kept", async () => {
  // Far more than one `vp run verify` with failures in every part, which printed 245,000 characters.
  const script = `
    console.log("the first line");
    console.error("the first error");
    for (let line = 0; line < 20_000; line++) console.log("x".repeat(99));
    console.log("the last line");
  `;

  const { code, output } = await execute(repositoryRoot, process.execPath, ["--eval", script], {
    env: cleanEnvironment(),
  });

  expect(code).toBe(0);
  expect(output.length, "the length of the output").toBeGreaterThan(2_000_000);
  // Not through `toContain`, which would print the whole output when it fails.
  for (const line of ["the first line", "the first error", "the last line"]) {
    expect(output.includes(line), `"${line}" is in the output`).toBe(true);
  }
});

// A clone's tests expect the normal limits and no trusted network, whatever this checkout has set.
test("the limits and the trusted network of this checkout do not reach a clone", () => {
  const names = ["LIMIT_LOGINS", "LIMIT_RESET_EMAILS_PER_ADDRESS", "TRUSTED_NETWORK"];
  const before = names.map((name) => [name, process.env[name]] as const);
  try {
    for (const name of names) process.env[name] = "set-here";

    const env = cleanEnvironment();

    expect(names.filter((name) => name in env)).toEqual([]);
  } finally {
    for (const [name, value] of before) {
      if (value === undefined) delete process.env[name];
      else process.env[name] = value;
    }
  }
});
