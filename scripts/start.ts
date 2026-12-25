// Starts everything and keeps running.
// For development, with changes appearing at once: vp run start
// For the browser tests, with production builds: node scripts/start.ts --test
import { join } from "node:path";
import { setTimeout as sleep } from "node:timers/promises";
import { applyChanges, removeDatabase } from "./database.ts";
import { isPortFree } from "./instance.ts";
import { atEnd, run, runCommand, startProgram, type Program } from "./programs.ts";
import {
  compose,
  readAddress,
  readPublishedPorts,
  requireDocker,
  stopServices,
} from "./services.ts";
import { deriveSettings, limitNames, loadAppSettings, root } from "./settings.ts";
import { findToolProblems } from "./tools.ts";

const web = join(root, "apps/web");
const api = join(root, "apps/api");
// Started with Node, because on Windows `vp` itself needs a shell.
const viteFile = join(web, "node_modules/vite-plus/bin/vp");

/** One line for each port that another program has. `own` are ports of this checkout's services. */
export async function findPortProblems(
  names: string[],
  settings: NodeJS.ProcessEnv,
  own: Set<number>,
  isFree = isPortFree,
): Promise<string[]> {
  const problems = names.map(async (name) => {
    const port = Number(settings[name]);
    if (own.has(port) || (await isFree(port))) return [];
    return [
      `Port ${port} is in use. Stop the program that has it, or change ${name} in .instance.env.`,
    ];
  });
  return (await Promise.all(problems)).flat();
}

const toLocalUrl = (port: string | undefined) => `http://127.0.0.1:${port}`;

/** The same settings with the names and ports of the test mode, so both modes can run at once. */
export function toTestSettings(settings: NodeJS.ProcessEnv): NodeJS.ProcessEnv {
  const changed = {
    ...settings,
    // The tests expect the normal ones, whatever a developer has set.
    ...Object.fromEntries(limitNames.map((name) => [name, undefined])),
    INSTANCE_NAME: `${settings.INSTANCE_NAME}-test`,
    WEB_PORT: settings.TEST_WEB_PORT,
    API_PORT: settings.TEST_API_PORT,
    POSTGRES_PORT: settings.TEST_POSTGRES_PORT,
    // With 0, Docker chooses a free port. A checkout has no port left in its block for these.
    SMTP_PORT: "0",
    MAIL_WEB_PORT: "0",
    ENABLE_TEST_LANGUAGE: "true",
  };
  return {
    ...deriveSettings(changed, settings.APP_VERSION!),
    // The tests open this address, and a form is accepted only from the one in the settings.
    WEB_URL: toLocalUrl(settings.TEST_WEB_PORT),
  };
}

/** What one web server of the test mode needs to run on this port. */
export function toWebServerSettings(settings: NodeJS.ProcessEnv, port: string): NodeJS.ProcessEnv {
  return {
    ...settings,
    HOST: "127.0.0.1",
    PORT: port,
    ORIGIN: toLocalUrl(port),
    WEB_URL: toLocalUrl(port),
    // Each test sends its own address, so that no test uses up the limits of another.
    ADDRESS_HEADER: "X-Forwarded-For",
  };
}

/**
 * Checks everything that the start needs, so that nothing starts when something is wrong.
 * `names` are the settings of the needed ports, and `adapt` makes the settings of the mode.
 */
async function check(
  names: string[],
  adapt = (settings: NodeJS.ProcessEnv) => settings,
): Promise<NodeJS.ProcessEnv> {
  const tools = findToolProblems();
  if (tools.length > 0) throw new Error(tools.join("\n"));
  const all = loadAppSettings();
  requireDocker();
  const settings = adapt(all);
  const ports = await findPortProblems(names, all, readPublishedPorts(settings));
  if (ports.length > 0) throw new Error(ports.join("\n"));
  return settings;
}

/** Fails as soon as one of the programs ends. */
const untilOneEnds = async (programs: Program[]): Promise<never> => {
  await Promise.race(programs.map((program) => program.ended));
  throw new Error("The web app or the API has ended, so everything was stopped.");
};

/** Waits until an address answers, by default with success. */
export async function answers(
  url: string,
  isReady = (response: Response) => response.ok,
): Promise<void> {
  for (;;) {
    const response = await fetch(url).catch(() => undefined);
    if (response && isReady(response)) return;
    // Without holding this command open when a program has ended before it answered.
    await sleep(250, undefined, { ref: false });
  }
}

async function startDevelopment(): Promise<void> {
  const settings = await check([
    "WEB_PORT",
    "API_PORT",
    "POSTGRES_PORT",
    "SMTP_PORT",
    "MAIL_WEB_PORT",
  ]);
  await compose(settings, "up", "--detach", "--wait");
  await applyChanges(settings);

  const programs = [
    startProgram("dotnet", ["watch", "--project", "src/LightsOut.Api", "--non-interactive"], {
      cwd: api,
      env: {
        ...settings,
        ASPNETCORE_ENVIRONMENT: "Development",
        ASPNETCORE_URLS: settings.API_INTERNAL_URL,
      },
    }),
    startProgram(
      process.execPath,
      [viteFile, "dev", "--host", "127.0.0.1", "--port", settings.WEB_PORT!, "--strictPort"],
      { cwd: web, env: settings },
    ),
  ];
  const ended = untilOneEnds(programs);
  const ready = Promise.all([
    answers(`http://127.0.0.1:${settings.WEB_PORT}`),
    // It has no page of its own.
    answers(settings.API_INTERNAL_URL!, () => true),
  ]);
  await Promise.race([ready, ended]);
  console.log(`
Everything is running. Ctrl+C stops the web app and the API.
  Web app  ${settings.WEB_URL}
  API      http://localhost:${settings.API_PORT}
  Mail     http://localhost:${settings.MAIL_WEB_PORT}
`);
  await ended;
}

// Nothing listens there. Unlike some low ports, fetch does not refuse this one by itself.
const nowhere = "http://127.0.0.1:2";

/**
 * Starts production builds on the TEST_* ports with their own Compose project and a new, empty
 * database, a second web server without an API, and their own Mailpit, whose page is at `mailUrl`.
 * Resolves when they can be used. `ended` fails when one of them ends.
 */
export async function startTestMode(): Promise<{ ended: Promise<never>; mailUrl: string }> {
  const settings = await check(
    ["TEST_WEB_PORT", "TEST_API_PORT", "TEST_POSTGRES_PORT", "TEST_OFFLINE_WEB_PORT"],
    toTestSettings,
  );
  atEnd(() => stopServices(settings));
  // These settings name the project of the test mode, never the one with the developer's data.
  await removeDatabase(settings);
  await Promise.all([
    compose(settings, "up", "--detach", "--wait"),
    run("dotnet", ["publish", "src/LightsOut.Api", "--configuration", "Release"], {
      cwd: api,
      env: settings,
    }),
    run(process.execPath, [viteFile, "build", "--logLevel", "warn"], { cwd: web, env: settings }),
  ]);
  await applyChanges(settings);

  const startWeb = (port: string, changes: NodeJS.ProcessEnv = {}) =>
    startProgram(process.execPath, ["build/index.js"], {
      cwd: web,
      env: { ...toWebServerSettings(settings, port), ...changes },
    });
  const offlinePort = settings.TEST_OFFLINE_WEB_PORT!;
  const ended = untilOneEnds([
    startProgram("dotnet", ["LightsOut.Api.dll"], {
      cwd: join(api, "src/LightsOut.Api/bin/Release/net10.0/publish"),
      env: {
        ...settings,
        SMTP_URL: `smtp://${readAddress(settings, "mailpit", 1025)}`,
        ASPNETCORE_ENVIRONMENT: "Production",
        ASPNETCORE_URLS: settings.API_INTERNAL_URL,
      },
    }),
    startWeb(settings.WEB_PORT!),
    startWeb(offlinePort, { API_INTERNAL_URL: nowhere, ENABLE_TEST_LANGUAGE: "false" }),
  ]);
  const ready = Promise.all([
    answers(`http://127.0.0.1:${settings.WEB_PORT}`),
    answers(`http://127.0.0.1:${offlinePort}`),
    answers(settings.API_INTERNAL_URL!, () => true),
  ]);
  await Promise.race([ready, ended]);
  const mailUrl = `http://${readAddress(settings, "mailpit", 8025)}`;
  console.log(`\nThe test mode is running at ${settings.WEB_URL}, with its emails at ${mailUrl}\n`);
  return { ended, mailUrl };
}

if (import.meta.main) {
  await runCommand(async () => {
    if (process.argv.includes("--test")) await (await startTestMode()).ended;
    else await startDevelopment();
  });
}
