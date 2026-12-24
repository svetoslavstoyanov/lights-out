// Starts everything for development and keeps running: vp run start
import { join } from "node:path";
import { setTimeout as sleep } from "node:timers/promises";
import { applyChanges } from "./database.ts";
import { isPortFree } from "./instance.ts";
import { runCommand, startProgram, type Program } from "./programs.ts";
import { compose, readPublishedPorts, requireDocker } from "./services.ts";
import { loadAppSettings, root } from "./settings.ts";
import { findToolProblems } from "./tools.ts";

const web = join(root, "apps/web");
const api = join(root, "apps/api");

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

/** Checks everything that the start needs, so that nothing starts when something is wrong. */
async function check(names: string[]): Promise<NodeJS.ProcessEnv> {
  const tools = findToolProblems();
  if (tools.length > 0) throw new Error(tools.join("\n"));
  const settings = loadAppSettings();
  requireDocker();
  const ports = await findPortProblems(names, settings, readPublishedPorts(settings));
  if (ports.length > 0) throw new Error(ports.join("\n"));
  return settings;
}

const fails = async (programs: Program[]): Promise<never> => {
  await Promise.race(programs.map((program) => program.ended));
  throw new Error("The web app or the API has ended, so everything was stopped.");
};

/** Waits until an address answers, by default with success. */
async function answers(url: string, isReady = (response: Response) => response.ok): Promise<void> {
  for (;;) {
    const response = await fetch(url).catch(() => undefined);
    if (response && isReady(response)) return;
    await sleep(250);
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
      // Without a shell, which Windows needs for `vp` itself.
      [
        join(web, "node_modules/vite-plus/bin/vp"),
        "dev",
        "--host",
        "127.0.0.1",
        "--port",
        settings.WEB_PORT!,
        "--strictPort",
      ],
      { cwd: web, env: settings },
    ),
  ];
  const ended = fails(programs);
  const ready = Promise.all([
    answers(`http://127.0.0.1:${settings.WEB_PORT}`),
    // It has no page of its own.
    answers(settings.API_INTERNAL_URL!, () => true),
  ]);
  await Promise.race([ready, ended]);
  console.log(`
Everything is running. Ctrl+C stops the web app and the API.
  Web app  http://localhost:${settings.WEB_PORT}
  API      http://localhost:${settings.API_PORT}
  Mail     http://localhost:${settings.MAIL_WEB_PORT}
`);
  await ended;
}

if (import.meta.main) await runCommand(startDevelopment);
