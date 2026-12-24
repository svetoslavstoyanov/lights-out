import { defineConfig } from "vite-plus";

export default defineConfig({
  fmt: {
    // Documents and agent files are written by hand and by other tools.
    ignorePatterns: ["**/*.md", ".claude/**", ".specify/**", "specs/**"],
  },
  lint: {
    ignorePatterns: [".claude/**", ".specify/**"],
  },
});
