import { chmodSync, existsSync, mkdtempSync, writeFileSync } from "node:fs";
import { delimiter, join } from "node:path";
import { expect } from "@playwright/test";
import { reserveStacks } from "../support/app.ts";
import { makeTemporaryClone, type TemporaryClone } from "../support/clone.ts";
import { execute, type Result } from "../support/commands.ts";
import { changeSetting, containers, instanceName, port } from "../support/instance.ts";
import { isListening } from "../support/ports.ts";
import { discard, test } from "../support/prepared.ts";

// The main error of the install and the start command: nothing starts, the exit code is not 0, the
// message says what to do, and no setting's value is printed. The unit tests in scripts/ have the
// other messages.

/** What the program printed, without the command lines that `vp run` repeats. */
const message = ({ output }: Result) =>
  output
    .split("\n")
    .filter((line) => !line.startsWith("$ "))
    .join("\n");

async function refusal(
  clone: TemporaryClone,
  command: string,
  args: string[],
  patterns: RegExp[],
  env: NodeJS.ProcessEnv = clone.env,
): Promise<void> {
  // Taken in case the product is wrong and starts after all.
  const stacks = await reserveStacks();
  try {
    const result = await execute(clone.path, command, args, { env, minutes: 3 });
    expect(result.code, `exit code of a command that must fail:\n${result.output}`).not.toBeNull();
    expect(result.code, result.output).not.toBe(0);
    for (const pattern of patterns) expect(message(result)).toMatch(pattern);
    // With either separator, because a database user's name has underscores.
    expect(result.output, "a setting's value").not.toMatch(/qa.hidden.7f3a/);
  } finally {
    stacks.release();
  }
}

/** An environment where `dotnet` answers every call with an old version. */
function withOldDotnet(clone: TemporaryClone): NodeJS.ProcessEnv {
  const env = { ...clone.env };
  const key = Object.keys(env).find((name) => name.toUpperCase() === "PATH")!;
  const folder = mkdtempSync(join(clone.directory, "old-dotnet-"));
  // `dotnet --list-sdks` adds a folder to each version.
  writeFileSync(join(folder, "dotnet"), `#!/bin/sh\necho "8.0.100 [/nowhere]"\n`);
  chmodSync(join(folder, "dotnet"), 0o755);
  writeFileSync(join(folder, "dotnet.cmd"), "@echo 8.0.100 [/nowhere]\r\n");
  env[key] = `${folder}${delimiter}${env[key]}`;
  return env;
}

test("US1-AS3 setup with an old .NET SDK names it and the version needed, and writes nothing", async () => {
  test.setTimeout(10 * 60_000);
  const clone = makeTemporaryClone();
  try {
    await refusal(
      clone,
      process.execPath,
      ["scripts/setup.ts"],
      [/(\.NET|\bdotnet)\b.*\b10\b/i],
      withOldDotnet(clone),
    );
    for (const made of ["node_modules/.modules.yaml", ".env", ".instance.env"]) {
      expect(existsSync(join(clone.path, made)), made).toBe(false);
    }
  } finally {
    discard(clone);
  }
});

// Part of every value the test puts into a setting. It must never be printed.
const hidden = "qa-hidden-7f3a";
const secrets = {
  PRODUCT_NAME: `Name ${hidden}`,
  PRODUCT_DOMAIN: `${hidden}.example`,
  POSTGRES_USER: `user_${hidden.replaceAll("-", "_")}`,
  POSTGRES_PASSWORD: `password-${hidden}`,
  SUPPORT_EMAIL: `${hidden} is no address`,
};

test("US1-AS3 an invalid setting is named with its file, and no setting's value is printed", async ({
  prepared,
}) => {
  test.setTimeout(10 * 60_000);
  const file = join(prepared.path, ".env");
  const restores = Object.entries(secrets).map(([name, value]) => changeSetting(file, name, value));
  try {
    await refusal(
      prepared,
      "vp",
      ["run", "start"],
      [/\bSUPPORT_EMAIL\b/, /(?<![\w.])\.env(?!\w|\.\w)/],
    );

    const name = instanceName(prepared.path);
    expect([...containers(name), ...containers(`${name}-test`)], "containers").toEqual([]);
    for (const setting of ["WEB_PORT", "API_PORT"]) {
      expect(await isListening(port(prepared.path, setting)), `${setting} is in use`).toBe(false);
    }
  } finally {
    restores[0]();
  }
});
