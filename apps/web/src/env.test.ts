import type { EnvVarConfig } from "@sveltejs/kit/env";
import { afterEach, expect, it, vi } from "vite-plus/test";

const valid: Record<string, string> = {
  PRODUCT_NAME: "Test Product",
  PRODUCT_DOMAIN: "localhost",
  SUPPORT_EMAIL: "support@example.com",
  ENABLE_TEST_LANGUAGE: "false",
  API_INTERNAL_URL: "http://127.0.0.1:5080",
  WEB_URL: "https://example.com",
  APP_VERSION: "1.2.3",
};

/** The checked value of each setting, or the messages about it. */
async function check(settings: Record<string, string | undefined>, building = false) {
  vi.resetModules();
  vi.doMock("$app/env", () => ({ building }));
  const { variables } = await import("./env.ts");
  return Object.fromEntries(
    Object.entries(variables).map(([name, { schema }]) => {
      const result = schema.safeParse(settings[name]);
      return [name, result.success ? result.data : result.error.issues.map((one) => one.message)];
    }),
  );
}

afterEach(() => {
  vi.doUnmock("$app/env");
});

it("accepts valid settings, with the test language as true or false", async () => {
  expect(await check(valid)).toEqual({ ...valid, ENABLE_TEST_LANGUAGE: false });
  expect(await check({ ...valid, ENABLE_TEST_LANGUAGE: "true" })).toMatchObject({
    ENABLE_TEST_LANGUAGE: true,
  });
});

it.each(Object.keys(valid))("refuses a missing or empty %s", async (name) => {
  for (const value of [undefined, ""]) {
    expect((await check({ ...valid, [name]: value }))[name]).toEqual([expect.any(String)]);
  }
});

it.each(["SUPPORT_EMAIL", "ENABLE_TEST_LANGUAGE", "API_INTERNAL_URL", "WEB_URL"])(
  "refuses a wrong %s without repeating it",
  async (name) => {
    const result = (await check({ ...valid, [name]: "hidden7f3a" }))[name];

    expect(result).toEqual([expect.any(String)]);
    expect(JSON.stringify(result)).not.toContain("hidden7f3a");
  },
);

it.each(["https://example.com/", "https://example.com/play", "ftp://example.com", "example.com"])(
  "refuses WEB_URL=%s, which is no address of a website without a path",
  async (value) => {
    expect((await check({ ...valid, WEB_URL: value })).WEB_URL).toEqual([expect.any(String)]);
  },
);

it("needs no settings while the app is built", async () => {
  for (const value of Object.values(await check({}, true))) expect(value).not.toBeInstanceOf(Array);
});

it("lets only the settings that pages show reach the browser, and fixes none in the build", async () => {
  vi.resetModules();
  const { variables } = await import("./env.ts");
  const settings = Object.entries<EnvVarConfig<unknown>>(variables);

  expect(settings.filter(([, one]) => one.public).map(([name]) => name)).toEqual([
    "PRODUCT_NAME",
    "PRODUCT_DOMAIN",
    "SUPPORT_EMAIL",
    "APP_VERSION",
  ]);
  // One build runs in every environment, so each server reads its own values when it starts.
  expect(settings.filter(([, one]) => one.static)).toEqual([]);
});
