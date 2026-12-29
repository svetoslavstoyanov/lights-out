// Reads and checks the settings of this checkout. The files and their order are in
// specs/001-project-setup/contracts/configuration.md.
import { existsSync, readFileSync } from "node:fs";
import { isIP } from "node:net";
import { join } from "node:path";
import { parseEnv } from "node:util";

/** The folder of this checkout. */
export const root = join(import.meta.dirname, "..");

interface Setting {
  name: string;
  /** Where to set it when it is missing. */
  file: ".env" | ".instance.env";
  /** What a value must be, for the message. Without a rule, any text is fine. */
  rule?: { text: string; accepts: (value: string) => boolean };
  /** It may be left out. When it is there, it needs a value. */
  optional?: true;
}

/** The ports of a checkout, in the order they have in a block of ten. */
export const portNames = [
  "WEB_PORT",
  "API_PORT",
  "POSTGRES_PORT",
  "SMTP_PORT",
  "MAIL_WEB_PORT",
  "TEST_WEB_PORT",
  "TEST_API_PORT",
  "TEST_POSTGRES_PORT",
  "TEST_OFFLINE_WEB_PORT",
] as const;

const email = {
  text: "an email address",
  accepts: (value: string) => /^[^\s@]+@[^\s@]+$/.test(value),
};
const trueOrFalse = {
  text: "true or false",
  accepts: (value: string) => value === "true" || value === "false",
};
const port = {
  text: "a port, a whole number from 1 to 65535",
  accepts: (value: string) => /^\d+$/.test(value) && Number(value) >= 1 && Number(value) <= 65535,
};

const limit = {
  text: "a whole number of at least 1",
  accepts: (value: string) => /^\d+$/.test(value) && Number(value) >= 1,
};
const network = {
  text: "a network, such as 172.16.0.0/12",
  accepts: (value: string) => {
    const [address, length, ...rest] = value.split("/");
    const bits = isIP(address!) === 6 ? 128 : 32;
    return (
      isIP(address!) > 0 && /^\d+$/.test(length ?? "") && Number(length) <= bits && !rest.length
    );
  },
};

/** The limits against misuse. The API has their defaults. */
export const limitNames = [
  "LIMIT_LOGINS",
  "LIMIT_SIGN_UPS",
  "LIMIT_EMAIL_REQUESTS",
  "LIMIT_RESET_EMAILS_PER_ADDRESS",
  "LIMIT_OTHER_EMAILS_PER_ADDRESS",
  "LIMIT_NAME_CHANGES",
];

const known: Setting[] = [
  { name: "PRODUCT_NAME", file: ".env" },
  { name: "PRODUCT_DOMAIN", file: ".env" },
  { name: "SUPPORT_EMAIL", file: ".env", rule: email },
  { name: "POSTGRES_USER", file: ".env" },
  { name: "POSTGRES_PASSWORD", file: ".env" },
  { name: "ENABLE_TEST_LANGUAGE", file: ".env", rule: trueOrFalse },
  { name: "INSTANCE_NAME", file: ".instance.env" },
  { name: "POSTGRES_DB", file: ".instance.env" },
  ...portNames.map((name): Setting => ({ name, file: ".instance.env", rule: port })),
  ...limitNames.map((name): Setting => ({ name, file: ".env", rule: limit, optional: true })),
  { name: "TRUSTED_NETWORK", file: ".env", rule: network, optional: true },
];

/**
 * The environment for the project's programs: `env` with the settings from the files added.
 * Throws one message with every missing or wrong setting. It never contains a value.
 */
export function loadSettings(checkout: string, env: NodeJS.ProcessEnv): NodeJS.ProcessEnv {
  if (!existsSync(join(checkout, ".env")) || !existsSync(join(checkout, ".instance.env"))) {
    throw new Error("This checkout is not set up yet. Run: node scripts/setup.ts");
  }

  // The first place that has a setting wins.
  const files = [".instance.env", ".env.local", ".env"]
    .filter((file) => existsSync(join(checkout, file)))
    .map((file) => ({ place: file, values: parseEnv(readFileSync(join(checkout, file), "utf8")) }));
  const places = [{ place: "the environment", values: env }, ...files];

  const problems = known.flatMap(({ name, file, rule, optional }) => {
    const found = places.find(({ values }) => values[name] !== undefined);
    const value = found?.values[name];
    if (value === undefined && optional) return [];
    if (!value?.trim()) return [`${name} is missing. Set it in ${found?.place ?? file}.`];
    if (rule && !rule.accepts(value)) {
      return [`${name} must be ${rule.text}. Change it in ${found?.place}.`];
    }
    return [];
  });
  if (problems.length > 0) throw new Error(problems.join("\n"));

  return Object.assign({}, ...places.toReversed().map(({ values }) => values));
}

/** A value for a .NET connection string. */
const quote = (value: string | undefined) => `"${value?.replaceAll('"', '""')}"`;

/** `settings` with the ones that the apps need and that are made from others. */
export function deriveSettings(settings: NodeJS.ProcessEnv, version: string): NodeJS.ProcessEnv {
  const database = [
    "Host=127.0.0.1",
    `Port=${settings.POSTGRES_PORT}`,
    `Database=${quote(settings.POSTGRES_DB)}`,
    `Username=${quote(settings.POSTGRES_USER)}`,
    `Password=${quote(settings.POSTGRES_PASSWORD)}`,
  ];
  return {
    ...settings,
    API_INTERNAL_URL: `http://127.0.0.1:${settings.API_PORT}`,
    SMTP_URL: `smtp://127.0.0.1:${settings.SMTP_PORT}`,
    WEB_URL: `http://localhost:${settings.WEB_PORT}`,
    APP_VERSION: version,
    ConnectionStrings__Database: database.join(";"),
  };
}

/** Everything the apps need in this checkout, from its files and the environment. */
export function loadAppSettings(): NodeJS.ProcessEnv {
  const { version } = JSON.parse(readFileSync(join(root, "package.json"), "utf8"));
  return deriveSettings(loadSettings(root, process.env), version);
}
