import { defineConfig } from "vite-plus";

export default defineConfig({
  fmt: {
    svelte: true,
    // Documents and agent files are written by hand, lock files by NuGet.
    // The OpenAPI file, the API client and the test language are written by `vp run generate`.
    ignorePatterns: [
      "**/*.md",
      "**/packages.lock.json",
      "apps/api/openapi/**",
      "apps/web/messages/en-XA.json",
      "packages/api-client/src/generated/**",
      ".claude/**",
      ".specify/**",
      "specs/**",
    ],
  },
  lint: {
    ignorePatterns: [".claude/**", ".specify/**", "packages/api-client/src/generated/**"],
    categories: { correctness: "error", suspicious: "error" },
    // Types are checked by svelte-check and tsc with TypeScript 6.
    options: { typeAware: false, typeCheck: false, denyWarnings: true },
  },
  test: {
    projects: [
      "apps/web",
      "packages/*",
      { test: { name: "scripts", include: ["scripts/**/*.test.ts"] } },
    ],
  },
});
