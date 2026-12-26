import { join } from "node:path";
import adapter from "@sveltejs/adapter-node";
import { paraglideVitePlugin } from "@inlang/paraglide-js";
import { sveltekit } from "@sveltejs/kit/vite";
import tailwindcss from "@tailwindcss/vite";
import { defineConfig, lazyPlugins, type Plugin } from "vite-plus";

/**
 * Lists every file whose code the browser receives, for the licences: scripts/notices.ts.
 * Vite's own `build.license` leaves out styles, code that tools copied and Vite's own code.
 * The folder `.vite` is not served.
 */
const listModules: Plugin = {
  name: "list-modules",
  applyToEnvironment: ({ name }) => name === "client",
  generateBundle(_, bundle) {
    const modules = Object.values(bundle).flatMap((file) =>
      file.type === "chunk" ? file.moduleIds : [],
    );
    this.emitFile({
      type: "asset",
      fileName: ".vite/modules.json",
      source: JSON.stringify(modules, null, 2),
    });
  },
};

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
      // Agreed in specs/002-accounts/contracts/web.md. SvelteKit adds a new nonce for each page to
      // `script-src`. The other headers are in src/lib/server/headers.ts.
      csp: {
        directives: {
          "default-src": ["self"],
          "connect-src": ["self"],
          "font-src": ["self"],
          "form-action": ["self"],
          "script-src": ["self"],
          "style-src": ["self"],
          // app.html and SvelteKit itself use style attributes.
          "style-src-attr": ["unsafe-inline"],
          "img-src": ["self", "data:"],
          "object-src": ["none"],
          "base-uri": ["none"],
          "frame-ancestors": ["none"],
        },
      },
      // Tests write generated files without settings. A running dev server would load those.
      outDir: process.env.VITEST ? ".svelte-kit/test" : ".svelte-kit",
    }),
    paraglideVitePlugin({ project: join(import.meta.dirname, "project.inlang") }),
    listModules,
  ]),
});
