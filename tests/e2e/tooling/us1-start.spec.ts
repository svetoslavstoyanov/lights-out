import { readFileSync } from "node:fs";
import { join } from "node:path";
import { expect } from "@playwright/test";
import { reserveStacks, startApp, stopServices } from "../support/app.ts";
import { makeTemporaryClone } from "../support/clone.ts";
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
