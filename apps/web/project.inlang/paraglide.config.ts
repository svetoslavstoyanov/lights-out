import { defineConfig } from "@inlang/paraglide-js";

// Read by the Vite plugin and by the `paraglide-js compile` command.
export default defineConfig({
  outdir: "./src/lib/paraglide",
  // The language is never part of the address.
  strategy: ["cookie", "baseLocale"],
  // The same files for development and builds. Otherwise a build breaks a running dev server.
  outputStructure: "message-modules",
  emitTsDeclarations: true,
});
