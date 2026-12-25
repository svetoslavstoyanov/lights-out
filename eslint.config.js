import { defineConfig } from "eslint/config";
import svelte from "eslint-plugin-svelte";
import ts from "typescript-eslint";

// Only Svelte files. Oxlint checks everything else.
export default defineConfig([
  { ignores: [".tmp/", "**/build/", "**/.svelte-kit/", "**/paraglide/", ".claude/", ".specify/"] },
  {
    files: ["**/*.svelte", "**/*.svelte.ts"],
    extends: [ts.configs.recommended, svelte.configs.recommended, svelte.configs.prettier],
    languageOptions: {
      parserOptions: { parser: ts.parser },
    },
    linterOptions: { reportUnusedDisableDirectives: "error" },
  },
]);
