import { readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { expect } from "@playwright/test";
import { reserveStacks, startApp, stopServices, withApp } from "../support/app.ts";
import { makeTemporaryClone } from "../support/clone.ts";
import { repositoryRoot } from "../support/commands.ts";
import {
  changeSetting,
  containers,
  docker,
  instanceName,
  instanceSetting,
  port,
  portSettings,
} from "../support/instance.ts";
import { isListening } from "../support/ports.ts";
import { discard, install, test } from "../support/prepared.ts";

const body = (url: string) =>
  fetch(url, { signal: AbortSignal.timeout(10_000) })
    .then((response) => response.text())
    .catch(() => "");

test("US1-AS1 the README gives one command to install and one to start", () => {
  const readme = readFileSync(join(repositoryRoot, "README.md"), "utf8");

  expect(readme).toContain("node scripts/setup.ts");
  expect(readme).toContain("vp run start");
});

test("US1-AS1 SC-001 SC-002 one command installs a fresh copy and one starts everything", async () => {
  test.setTimeout(40 * 60_000);
  const clone = makeTemporaryClone();

  try {
    const stacks = await reserveStacks();
    try {
      const cloned = Date.now();
      await install(clone.path, clone.env);

      // Every port comes from INSTANCE_PORT_BASE, and the names belong together.
      expect(portSettings.map((name) => port(clone.path, name))).toEqual(
        portSettings.map((_, offset) => clone.portBase + offset),
      );
      const name = instanceName(clone.path);
      expect(instanceSetting(clone.path, "POSTGRES_DB")).toBe(
        name.replace("lights-out-", "lights_out_"),
      );

      let app = await startApp(stacks, clone.path);
      expect(Date.now() - cloned, "SC-001: milliseconds to the running app").toBeLessThan(
        15 * 60_000,
      );
      expect(app.program.output(), "the printed web address").toMatch(
        new RegExp(`https?://(localhost|127\\.0\\.0\\.1):${port(clone.path, "WEB_PORT")}\\b`),
      );

      const services = containers(name);
      expect(services.map((service) => service.image).join(" ")).toMatch(/postgres/);
      expect(services.map((service) => service.image).join(" ")).toMatch(/mailpit/);
      const addresses = services.flatMap((service) =>
        docker(
          "inspect",
          "--format",
          "{{range .NetworkSettings.Ports}}{{range .}}{{.HostIp}} {{end}}{{end}}",
          service.id,
        )
          .split(/\s+/)
          .filter(Boolean),
      );
      expect([...new Set(addresses)], "addresses the services listen on").toEqual(["127.0.0.1"]);

      // Ctrl+C stops the web app and the API. The services stay.
      const ended = await app.program.interrupt(30_000);
      if (process.platform !== "win32") expect(ended, "the start command ended").toBe(true);
      await app.stop();
      for (const setting of ["WEB_PORT", "API_PORT"]) {
        await expect
          .poll(() => isListening(port(clone.path, setting)), { message: `${setting} is free` })
          .toBe(false);
      }
      expect(containers(name), "services after Ctrl+C").toHaveLength(services.length);

      await stopServices(clone.path);
      expect(containers(name), "services after `vp run stop`").toEqual([]);

      const again = Date.now();
      app = await startApp(stacks, clone.path);
      const seconds = (Date.now() - again) / 1000;
      await app.stop();
      await stopServices(clone.path);
      expect(seconds, "SC-002: seconds to start again").toBeLessThan(60);
    } finally {
      stacks.release();
    }
  } finally {
    discard(clone);
  }
});

test("US1-AS1 installing again succeeds and keeps the settings files", async ({ prepared }) => {
  test.setTimeout(10 * 60_000);
  const env = join(prepared.path, ".env");
  const instance = join(prepared.path, ".instance.env");
  const restore = changeSetting(env, "PRODUCT_NAME", "Kept by setup");

  try {
    const before = [readFileSync(env, "utf8"), readFileSync(instance, "utf8")];

    await install(prepared.path, prepared.env);

    expect([readFileSync(env, "utf8"), readFileSync(instance, "utf8")]).toEqual(before);
  } finally {
    restore();
  }
});

test("US1-AS2 a changed page and a changed API answer appear without a restart", async ({
  prepared,
}) => {
  test.setTimeout(10 * 60_000);
  const program = join(prepared.path, "apps/api/src/LightsOut.Api/Program.cs");
  const page = join(prepared.path, "apps/web/src/routes/+page.svelte");
  const originals = [program, page].map((file) => [file, readFileSync(file, "utf8")]);
  const [[, programText], [, pageText]] = originals;

  // An endpoint of the test's own, there before the start. Only its answer changes later.
  const run = /^.*\bapp\.Run(Async)?\(/m;
  expect(programText, "where Program.cs runs the app").toMatch(run);
  const withEndpoint = programText.replace(
    run,
    (line) => `app.MapGet("/api/v1/qa-probe", () => "answer-before");\n${line}`,
  );

  try {
    writeFileSync(program, withEndpoint);
    await withApp(prepared.path, async (app) => {
      const direct = `${app.apiUrl}/api/v1/qa-probe`;
      const forwarded = `${app.url}/api/v1/qa-probe`;
      expect(await body(direct)).toBe("answer-before");
      expect(await body(forwarded), "/api is forwarded to the API").toBe("answer-before");

      writeFileSync(program, withEndpoint.replace("answer-before", "answer-after"));
      writeFileSync(page, `${pageText}\n<p>changed-while-running</p>\n`);

      await expect.poll(() => body(direct), { timeout: 90_000 }).toBe("answer-after");
      expect(await body(forwarded)).toBe("answer-after");
      await expect
        .poll(() => body(`${app.url}/`), { timeout: 60_000 })
        .toContain("changed-while-running");
      expect(app.program.running(), "the same start command still runs").toBe(true);
    });
  } finally {
    for (const [file, text] of originals) writeFileSync(file, text);
  }
});
