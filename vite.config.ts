import { defineConfig } from "vite-plus";

export default defineConfig({
  fmt: {
    svelte: true,
    // Documents and agent files are written by hand and by other tools.
    ignorePatterns: ["**/*.md", ".claude/**", ".specify/**", "specs/**"],
  },
  lint: {
    ignorePatterns: [".claude/**", ".specify/**"],
    categories: { correctness: "error", suspicious: "error" },
    // Types are checked by svelte-check and tsc with TypeScript 6.
    options: { typeAware: false, typeCheck: false, denyWarnings: true },
  },
});
