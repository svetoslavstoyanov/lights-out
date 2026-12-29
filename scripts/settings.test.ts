import { copyFileSync, mkdtempSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { afterEach, beforeEach, expect, it } from "vite-plus/test";
import { deriveSettings, loadSettings } from "./settings.ts";

const instance = `INSTANCE_NAME=lights-out-abcd1234
WEB_PORT=5173
API_PORT=5080
POSTGRES_PORT=54320
SMTP_PORT=10250
MAIL_WEB_PORT=8025
TEST_WEB_PORT=5174
TEST_API_PORT=5081
TEST_POSTGRES_PORT=54321
TEST_OFFLINE_WEB_PORT=5175
POSTGRES_DB=lights_out_abcd1234
`;

let root: string;

const write = (file: string, text: string) => writeFileSync(join(root, file), text);

beforeEach(() => {
  root = mkdtempSync(join(tmpdir(), "lights-out-settings-"));
  copyFileSync(join(import.meta.dirname, "../.env.example"), join(root, ".env"));
  write(".instance.env", instance);
});

afterEach(() => rmSync(root, { recursive: true, force: true }));

/** Adds lines to a file. The last line of a setting wins. */
const add = (file: string, lines: string) =>
  writeFileSync(join(root, file), `\n${lines}\n`, { flag: "a" });

function problems(env: NodeJS.ProcessEnv = {}): string {
  try {
    loadSettings(root, env);
  } catch (error) {
    return (error as Error).message;
  }
  return "";
}

it("accepts the example file, which has every shared setting", () => {
  const settings = loadSettings(root, {});

  expect(settings.PRODUCT_NAME).toBe("Lights Out");
  expect(settings.PRODUCT_DOMAIN).toBe("localhost");
  expect(settings.ENABLE_TEST_LANGUAGE).toBe("false");
  expect(settings.WEB_PORT).toBe("5173");
});

it("needs no limits and no trusted network, which the API knows or can do without", () => {
  const settings = loadSettings(root, {});

  expect(Object.keys(settings).filter((name) => /^(LIMIT_|TRUSTED_)/.test(name))).toEqual([]);
});

it.each([
  ["LIMIT_LOGINS", "1"],
  ["LIMIT_OTHER_EMAILS_PER_ADDRESS", "1000"],
  ["LIMIT_NAME_CHANGES", "1"],
  ["TRUSTED_NETWORK", "172.16.0.0/12"],
  ["TRUSTED_NETWORK", "fd00::/8"],
])("accepts %s=%s", (name, value) => {
  add(".env", `${name}=${value}`);

  expect(loadSettings(root, {})[name]).toBe(value);
});

it("prefers the environment, then .instance.env, then .env.local, then .env", () => {
  add(".env", "A=env\nB=env\nC=env\nD=env");
  write(".env.local", "B=local\nC=local\nD=local\n");
  add(".instance.env", "C=instance\nD=instance");

  expect(loadSettings(root, { D: "real" })).toMatchObject({
    A: "env",
    B: "local",
    C: "instance",
    D: "real",
  });
});

it.each([".env", ".instance.env"])("names the setup command when %s is missing", (file) => {
  rmSync(join(root, file));

  expect(problems()).toContain("node scripts/setup.ts");
});

it("names a missing or empty setting and the file to change", () => {
  write(".env", "PRODUCT_NAME=\n");
  write(".instance.env", instance.replace(/^API_PORT.*\n/m, ""));

  expect(problems()).toContain("PRODUCT_NAME is missing. Set it in .env.");
  expect(problems()).toContain("POSTGRES_PASSWORD is missing. Set it in .env.");
  expect(problems()).toContain("API_PORT is missing. Set it in .instance.env.");
});

it.each([
  [".env", "ENABLE_TEST_LANGUAGE", "yes-hidden", "true or false"],
  [".env", "SUPPORT_EMAIL", "hidden is no address", "an email address"],
  [".instance.env", "WEB_PORT", "80hidden", "a port, a whole number from 1 to 65535"],
  [".instance.env", "WEB_PORT", "80.5", "a port, a whole number from 1 to 65535"],
  [".instance.env", "TEST_OFFLINE_WEB_PORT", "65536", "a port, a whole number from 1 to 65535"],
  [".env", "LIMIT_LOGINS", "00", "a whole number of at least 1"],
  [".env", "LIMIT_SIGN_UPS", "-77", "a whole number of at least 1"],
  [".env", "LIMIT_EMAIL_REQUESTS", "7.5", "a whole number of at least 1"],
  [".env", "LIMIT_RESET_EMAILS_PER_ADDRESS", "hidden", "a whole number of at least 1"],
  [".env", "LIMIT_OTHER_EMAILS_PER_ADDRESS", "7 hidden", "a whole number of at least 1"],
  [".env", "LIMIT_NAME_CHANGES", "0", "a whole number of at least 1"],
  [".env", "TRUSTED_NETWORK", "hidden/8", "a network, such as 172.16.0.0/12"],
  [".env", "TRUSTED_NETWORK", "10.7.0.0", "a network, such as 172.16.0.0/12"],
  [".env", "TRUSTED_NETWORK", "10.7.0.0/33", "a network, such as 172.16.0.0/12"],
])("in %s, refuses %s=%s without printing the value", (file, name, value, rule) => {
  add(file, `${name}="${value}"`);

  expect(problems()).toContain(`${name} must be ${rule}. Change it in ${file}.`);
  expect(problems()).not.toContain(value);
});

it("refuses an optional setting without a value", () => {
  add(".env", "LIMIT_LOGINS=");

  expect(problems()).toContain("LIMIT_LOGINS is missing. Set it in .env.");
});

it("names the place that a wrong value really comes from", () => {
  write(".env.local", "SUPPORT_EMAIL=wrong\n");

  expect(problems({ WEB_PORT: "wrong" })).toContain(
    "WEB_PORT must be a port, a whole number from 1 to 65535. Change it in the environment.",
  );
  expect(problems()).toContain("SUPPORT_EMAIL must be an email address. Change it in .env.local.");
});

it("makes the settings of the apps from the others", () => {
  const settings = deriveSettings({ ...loadSettings(root, {}), API_INTERNAL_URL: "old" }, "1.2.3");

  expect(settings).toMatchObject({
    PRODUCT_NAME: "Lights Out",
    API_INTERNAL_URL: "http://127.0.0.1:5080",
    SMTP_URL: "smtp://127.0.0.1:10250",
    WEB_URL: "http://localhost:5173",
    APP_VERSION: "1.2.3",
    ConnectionStrings__Database:
      'Host=127.0.0.1;Port=54320;Database="lights_out_abcd1234";Username="lights_out";Password="local-only"',
  });
});

it("quotes a password with special characters in the connection string", () => {
  const settings = deriveSettings(loadSettings(root, { POSTGRES_PASSWORD: 'a;b"c' }), "1.2.3");

  expect(settings.ConnectionStrings__Database).toContain('Password="a;b""c"');
});
