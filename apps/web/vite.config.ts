import { join } from "node:path";
import adapter from "@sveltejs/adapter-node";
import { paraglideVitePlugin } from "@inlang/paraglide-js";
import { sveltekit } from "@sveltejs/kit/vite";
import tailwindcss from "@tailwindcss/vite";
import { defineConfig, lazyPlugins } from "vite-plus";

export default defineConfig({
  // Unit tests load this file from the repository root.
  root: import.meta.dirname,
  // In development, the browser reaches the API through the web app's own address.
  server: { proxy: { "/api": process.env.API_INTERNAL_URL ?? "" } },
  build: {
    // A font inside the CSS would be downloaded even when a page has no text that needs it.
    assetsInlineLimit: (file) => (file.endsWith(".woff2") ? false : undefined),
  },
  plugins: lazyPlugins(() => [
    tailwindcss(),
    sveltekit({
      compilerOptions: {
        // Force runes mode for the project, except for libraries. Can be removed in svelte 6.
        runes: ({ filename }) =>
          filename.split(/[/\\]/).includes("node_modules") ? undefined : true,
      },
      adapter: adapter(),
    }),
    paraglideVitePlugin({ project: join(import.meta.dirname, "project.inlang") }),
  ]),
});
