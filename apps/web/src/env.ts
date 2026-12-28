import { building } from "$app/env";
import { defineEnvVars } from "@sveltejs/kit/env";
import { z } from "zod";

/** A setting is checked when the server starts. The build runs without settings. */
const setting = <Value>(schema: z.ZodType<Value, string>, whileBuilding: Value) =>
  building ? schema.catch(whileBuilding) : schema;

const text = z.string().trim().min(1, "Must not be empty");

// A public setting reaches every browser. The others stay on the server. None is fixed in the build,
// so the same build runs in every environment.
export const variables = defineEnvVars({
  PRODUCT_NAME: { public: true, schema: setting(text, ""), description: "Product name" },
  PRODUCT_DOMAIN: { public: true, schema: setting(text, ""), description: "Product domain" },
  SUPPORT_EMAIL: {
    public: true,
    schema: setting(z.string().regex(/^[^\s@]+@[^\s@]+$/, "Must be an email address"), ""),
    description: "Support address",
  },
  ENABLE_TEST_LANGUAGE: {
    schema: setting(
      z.enum(["true", "false"], "Must be true or false").transform((value) => value === "true"),
      false,
    ),
    description: "Whether the test language en-XA is allowed",
  },
  API_INTERNAL_URL: {
    schema: setting(z.url("Must be a web address"), ""),
    description: "Address at which the web server reaches the API",
  },
  WEB_URL: {
    schema: setting(
      z.string().refine((value) => /^https?:/.test(value) && URL.parse(value)?.origin === value, {
        error: "Must be a web address without a path",
      }),
      "",
    ),
    description: "Address of the website that players use",
  },
  APP_VERSION: { public: true, schema: setting(text, ""), description: "Version of the app" },
});
