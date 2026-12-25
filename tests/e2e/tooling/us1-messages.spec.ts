import {
  existsSync,
  mkdtempSync,
  readdirSync,
  renameSync,
  symlinkSync,
  writeFileSync,
  chmodSync,
} from "node:fs";
import { delimiter, join, resolve } from "node:path";
import { expect } from "@playwright/test";
import { reserveStacks } from "../support/app.ts";
import { makeTemporaryClone, type TemporaryClone } from "../support/clone.ts";
import { execute, type Result } from "../support/commands.ts";
import { changeSetting, containers, instanceName, port } from "../support/instance.ts";
import { isListening, occupy } from "../support/ports.ts";
import { discard, test } from "../support/prepared.ts";

// Every row of "When something is wrong" in contracts/configuration.md: nothing starts, the exit
// code is not 0, the message says what to do, and no setting's value is printed.

// Part of every value the tests put into a setting. It must never be printed.
const hidden = "qa-hidden-7f3a";
const secrets = {
  PRODUCT_NAME: `Name ${hidden}`,
  PRODUCT_DOMAIN: `${hidden}.example`,
  SUPPORT_EMAIL: `${hidden}@example.com`,
  POSTGRES_USER: `user_${hidden.replaceAll("-", "_")}`,
  POSTGRES_PASSWORD: `password-${hidden}`,
};

const envFile = /(?<![\w.])\.env(?!\w|\.\w)/;
const instanceFile = /\.instance\.env\b/;
const setupCommand = /node scripts[/\\]setup\.ts/;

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

/** Runs `use` with the shared clone's settings holding values that must stay secret. */
async function withSecrets(clone: TemporaryClone, use: () => Promise<void>): Promise<void> {
  const file = join(clone.path, ".env");
  const restores = Object.entries(secrets).map(([name, value]) => changeSetting(file, name, value));
  try {
    await use();
  } finally {
    restores[0]();
  }
}

/** Nothing of the clone runs: no container and neither app. */
async function expectNothingStarted(name: string, ports: number[]): Promise<void> {
  expect([...containers(name), ...containers(`${name}-test`)], "containers").toEqual([]);
  for (const one of ports) expect(await isListening(one), `port ${one} is in use`).toBe(false);
}

const appPorts = (clone: string) => [port(clone, "WEB_PORT"), port(clone, "API_PORT")];

const startFails = async (
  clone: TemporaryClone,
  patterns: RegExp[],
  env?: NodeJS.ProcessEnv,
): Promise<void> => {
  await refusal(clone, "vp", ["run", "start"], patterns, env);
  await expectNothingStarted(instanceName(clone.path), appPorts(clone.path));
};

// ---------------------------------------------------------------------------------------------
// Tools. They are hidden or replaced only for the program that the test starts.

/**
 * An environment whose PATH lacks one program. On Windows the folders that hold it are left out.
 * Elsewhere a new folder links to every other program on the PATH.
 */
function withoutTool(clone: TemporaryClone, tool: string): NodeJS.ProcessEnv {
  const env = { ...clone.env };
  delete env.DOTNET_ROOT;
  const key = Object.keys(env).find((name) => name.toUpperCase() === "PATH")!;
  const folders = env[key]!.split(delimiter).filter((folder) => existsSync(folder));

  if (process.platform === "win32") {
    env[key] = folders
      .filter(
        (folder) =>
          !["exe", "cmd", "bat"].some((end) => existsSync(join(folder, `${tool}.${end}`))),
      )
      .join(delimiter);
    return env;
  }

  const links = mkdtempSync(join(clone.directory, `path-without-${tool}-`));
  const taken = new Set([tool]);
  for (const folder of folders) {
    for (const program of readdirSync(folder)) {
      if (taken.has(program)) continue;
      taken.add(program);
      symlinkSync(resolve(folder, program), join(links, program));
    }
  }
  env[key] = links;
  return env;
}

/** An environment where `tool` answers every call with an old version. */
function withOldTool(clone: TemporaryClone, tool: string, version: string): NodeJS.ProcessEnv {
  const env = withoutTool(clone, tool);
  const key = Object.keys(env).find((name) => name.toUpperCase() === "PATH")!;
  const folder = mkdtempSync(join(clone.directory, `old-${tool}-`));
  // `dotnet --list-sdks` adds a folder to each version.
  writeFileSync(
    join(folder, tool),
    `#!/bin/sh\ncase "$1" in --list-sdks) echo "${version} [/nowhere]";; *) echo "${version}";; esac\n`,
  );
  chmodSync(join(folder, tool), 0o755);
  writeFileSync(join(folder, `${tool}.cmd`), `@echo ${version}\r\n`);
  env[key] = `${folder}${delimiter}${env[key]}`;
  return env;
}

/** Setup must stop before it installs or writes anything. */
async function setupFails(
  patterns: RegExp[],
  environment: (clone: TemporaryClone) => NodeJS.ProcessEnv,
  nodeArguments: string[] = [],
): Promise<void> {
  const clone = makeTemporaryClone();
  try {
    await refusal(
      clone,
      process.execPath,
      [...nodeArguments, "scripts/setup.ts"],
      patterns,
      environment(clone),
    );
    for (const made of ["node_modules/.modules.yaml", ".env", ".instance.env"]) {
      expect(existsSync(join(clone.path, made)), made).toBe(false);
    }
  } finally {
    discard(clone);
  }
}

test.describe("US1-AS3 setup names a missing tool", () => {
  const tools = [
    { name: "git", program: "git", patterns: [/\bgit\b/i] },
    { name: "pnpm", program: "pnpm", patterns: [/\bpnpm\b.*\b12\b|\b12\b.*\bpnpm\b/i] },
    { name: "Vite+", program: "vp", patterns: [/Vite\+|\bvp\b/] },
    { name: "the .NET SDK", program: "dotnet", patterns: [/(\.NET|\bdotnet)\b.*\b10\b/i] },
    { name: "Docker", program: "docker", patterns: [/\bdocker\b/i] },
  ];
  for (const { name, program, patterns } of tools) {
    test(`US1-AS3 setup without ${name} names it`, async () => {
      test.setTimeout(10 * 60_000);
      await setupFails(patterns, (clone) => withoutTool(clone, program));
    });
  }
});

test("US1-AS3 setup with an old Node names it and the version needed", async () => {
  test.setTimeout(10 * 60_000);
  // Only the started program sees this version number.
  const old = `Object.defineProperty(process,"version",{value:"v24.0.0"});
    Object.defineProperty(process,"versions",{value:{...process.versions,node:"24.0.0"}})`;

  await setupFails([/\bNode(\.js)?\b.*\b26\b|\b26\b.*\bNode\b/i], (clone) => clone.env, [
    "--import",
    `data:text/javascript,${encodeURIComponent(old)}`,
  ]);
});

test("US1-AS3 setup with an old pnpm names it and the version needed", async () => {
  test.setTimeout(10 * 60_000);
  await setupFails([/\bpnpm\b.*\b12\b|\b12\b.*\bpnpm\b/i], (clone) =>
    withOldTool(clone, "pnpm", "9.0.0"),
  );
});

test("US1-AS3 setup with an old .NET SDK names it and the version needed", async () => {
  test.setTimeout(10 * 60_000);
  await setupFails([/(\.NET|\bdotnet)\b.*\b10\b/i], (clone) =>
    withOldTool(clone, "dotnet", "8.0.100"),
  );
});

for (const [name, program, pattern] of [
  ["the .NET SDK", "dotnet", /(\.NET|\bdotnet)\b.*\b10\b/i],
  ["Docker", "docker", /\bdocker\b/i],
] as const) {
  test(`US1-AS3 starting without ${name} names it`, async ({ prepared }) => {
    test.setTimeout(10 * 60_000);
    await startFails(prepared, [pattern], withoutTool(prepared, program));
  });
}

test("US1-AS3 starting while Docker is not running says to start it", async ({ prepared }) => {
  test.setTimeout(10 * 60_000);
  // Nothing listens on this port of the clone's own block.
  const env: NodeJS.ProcessEnv = {
    ...prepared.env,
    DOCKER_HOST: `tcp://127.0.0.1:${prepared.portBase + 9}`,
  };
  delete env.DOCKER_CONTEXT;

  await startFails(prepared, [/\bstart (the )?Docker\b|\bDocker\b.*\bstarted\b/i], env);
});

// ---------------------------------------------------------------------------------------------
// Settings

for (const name of ["PRODUCT_NAME", "POSTGRES_PASSWORD"]) {
  test(`US1-AS3 a missing ${name} is named, with the file to change`, async ({ prepared }) => {
    test.setTimeout(10 * 60_000);
    await withSecrets(prepared, async () => {
      changeSetting(join(prepared.path, ".env"), name, undefined);

      await startFails(prepared, [new RegExp(`\\b${name}\\b`), envFile]);
    });
  });
}

const invalid = [
  { name: "ENABLE_TEST_LANGUAGE", value: hidden, file: ".env", pattern: envFile },
  { name: "SUPPORT_EMAIL", value: `${hidden} is no address`, file: ".env", pattern: envFile },
  { name: "WEB_PORT", value: hidden, file: ".instance.env", pattern: instanceFile },
];
for (const { name, value, file, pattern } of invalid) {
  test(`US1-AS3 an invalid ${name} is named with its file, not its value`, async ({ prepared }) => {
    test.setTimeout(10 * 60_000);
    const webPorts = appPorts(prepared.path);
    const project = instanceName(prepared.path);
    await withSecrets(prepared, async () => {
      const restore = changeSetting(join(prepared.path, file), name, value);
      try {
        await refusal(prepared, "vp", ["run", "start"], [new RegExp(`\\b${name}\\b`), pattern]);
        await expectNothingStarted(project, webPorts);
      } finally {
        restore();
      }
    });
  });
}

// ---------------------------------------------------------------------------------------------
// Ports

for (const name of ["WEB_PORT", "API_PORT", "POSTGRES_PORT", "SMTP_PORT", "MAIL_WEB_PORT"]) {
  test(`edge case: a used ${name} is named, with the port and the file`, async ({ prepared }) => {
    test.setTimeout(10 * 60_000);
    const taken = port(prepared.path, name);
    const other = await occupy(taken);
    try {
      await withSecrets(prepared, async () => {
        await refusal(
          prepared,
          "vp",
          ["run", "start"],
          [new RegExp(`\\b${taken}\\b`), new RegExp(`\\b${name}\\b`), instanceFile],
        );
        await expectNothingStarted(
          instanceName(prepared.path),
          appPorts(prepared.path).filter((one) => one !== taken),
        );
      });
      expect(other.listening, "the other program keeps its port").toBe(true);
    } finally {
      other.close();
    }
  });
}

// ---------------------------------------------------------------------------------------------
// Setup

test("US1-AS3 starting a fresh copy names the setup command", async () => {
  test.setTimeout(10 * 60_000);
  const clone = makeTemporaryClone();
  try {
    await refusal(clone, "vp", ["run", "start"], [setupCommand]);
    expect(existsSync(join(clone.path, ".instance.env"))).toBe(false);
  } finally {
    discard(clone);
  }
});

test("US1-AS3 starting without .instance.env names the setup command", async ({ prepared }) => {
  test.setTimeout(10 * 60_000);
  const file = join(prepared.path, ".instance.env");
  const name = instanceName(prepared.path);
  const ports = appPorts(prepared.path);
  renameSync(file, `${file}.aside`);
  try {
    await refusal(prepared, "vp", ["run", "start"], [setupCommand]);
    await expectNothingStarted(name, ports);
  } finally {
    renameSync(`${file}.aside`, file);
  }
});
