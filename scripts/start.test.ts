import { spawnSync } from "node:child_process";
import { expect, it } from "vite-plus/test";
import { findPortProblems, toTestSettings, toWebServerSettings } from "./start.ts";

const settings = { WEB_PORT: "5173", API_PORT: "5080", POSTGRES_PORT: "54320" };
const free = async () => true;

it("accepts free ports", async () => {
  expect(await findPortProblems(["WEB_PORT", "API_PORT"], settings, new Set(), free)).toEqual([]);
});

it("names every used port, its setting and the file to change", async () => {
  expect(
    await findPortProblems(["WEB_PORT", "API_PORT"], settings, new Set(), async () => false),
  ).toEqual([
    "Port 5173 is in use. Stop the program that has it, or change WEB_PORT in .instance.env.",
    "Port 5080 is in use. Stop the program that has it, or change API_PORT in .instance.env.",
  ]);
});

it("does not count a port that this checkout's own services have", async () => {
  const own = new Set([54320]);

  expect(await findPortProblems(["POSTGRES_PORT"], settings, own, async () => false)).toEqual([]);
});

it("gives the test mode its own names and ports", () => {
  expect(
    toTestSettings({
      ...settings,
      INSTANCE_NAME: "lights-out-abcd1234",
      TEST_WEB_PORT: "5174",
      TEST_API_PORT: "5081",
      TEST_POSTGRES_PORT: "54321",
      SMTP_PORT: "10250",
      MAIL_WEB_PORT: "8025",
      ENABLE_TEST_LANGUAGE: "false",
    }),
  ).toMatchObject({
    INSTANCE_NAME: "lights-out-abcd1234-test",
    WEB_PORT: "5174",
    API_PORT: "5081",
    POSTGRES_PORT: "54321",
    // Docker chooses these.
    SMTP_PORT: "0",
    MAIL_WEB_PORT: "0",
    ENABLE_TEST_LANGUAGE: "true",
    // The address that the browser tests open, because a form is accepted only from there.
    WEB_URL: "http://127.0.0.1:5174",
  });
});

it("keeps the normal limits in the test mode, also when a developer has set others", () => {
  const limits = { LIMIT_LOGINS: "1", LIMIT_SIGN_UPS: "999", LIMIT_NAME_CHANGES: "2" };

  expect(toTestSettings({ ...settings, ...limits })).toMatchObject({
    LIMIT_LOGINS: undefined,
    LIMIT_SIGN_UPS: undefined,
    LIMIT_NAME_CHANGES: undefined,
  });
});

it("gives each web server of the test mode its own address, and lets tests choose the visitor's", () => {
  expect(toWebServerSettings({ ...settings, WEB_URL: "http://127.0.0.1:5174" }, "5175")).toEqual({
    ...settings,
    HOST: "127.0.0.1",
    PORT: "5175",
    ORIGIN: "http://127.0.0.1:5175",
    WEB_URL: "http://127.0.0.1:5175",
    ADDRESS_HEADER: "X-Forwarded-For",
  });
});

it("does not keep the command open while it waits for an answer that never comes", () => {
  const module = JSON.stringify(new URL("./start.ts", import.meta.url).href);
  const code = `import { answers } from ${module}; void answers("http://127.0.0.1:2");`;
  const { status } = spawnSync(process.execPath, ["--input-type=module", "-e", code], {
    timeout: 20_000,
  });

  expect(status).toBe(0);
});
