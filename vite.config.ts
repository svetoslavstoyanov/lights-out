import { defineConfig } from "vite-plus";

export default defineConfig({
  fmt: {
    svelte: true,
    // Documents and agent files are written by hand, lock files by NuGet.
    // The test language is written by scripts/test-language.ts.
    ignorePatterns: [
      "**/*.md",
      "**/packages.lock.json",
      "apps/web/messages/en-XA.json",
      ".claude/**",
      ".specify/**",
      "specs/**",
    ],
  },
  lint: {
    ignorePatterns: [".claude/**", ".specify/**"],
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
