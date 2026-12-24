import { afterEach, expect, it, vi } from "vite-plus/test";

const valid: Record<string, string> = {
  PRODUCT_NAME: "Test Product",
  PRODUCT_DOMAIN: "localhost",
  SUPPORT_EMAIL: "support@example.com",
  ENABLE_TEST_LANGUAGE: "false",
  API_INTERNAL_URL: "http://127.0.0.1:5080",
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

it.each(["SUPPORT_EMAIL", "ENABLE_TEST_LANGUAGE", "API_INTERNAL_URL"])(
  "refuses a wrong %s without repeating it",
  async (name) => {
    const result = (await check({ ...valid, [name]: "hidden7f3a" }))[name];

    expect(result).toEqual([expect.any(String)]);
    expect(JSON.stringify(result)).not.toContain("hidden7f3a");
  },
);

it("needs no settings while the app is built", async () => {
  for (const value of Object.values(await check({}, true))) expect(value).not.toBeInstanceOf(Array);
});
