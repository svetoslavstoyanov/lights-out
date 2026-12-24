import { svelte } from "@sveltejs/vite-plugin-svelte";
import { defineConfig, lazyPlugins } from "vite-plus";

// Only for the tests. The app that uses the components compiles them itself.
export default defineConfig({
  root: import.meta.dirname,
  plugins: lazyPlugins(() => [svelte({ configFile: false })]),
});
