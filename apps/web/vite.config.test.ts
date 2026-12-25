import { join } from "node:path";
import { expect, it } from "vite-plus/test";
import { resolveConfig } from "vite-plus";

it("keeps the tests out of the files that a running dev server reads", async () => {
  const configFile = join(import.meta.dirname, "vite.config.ts");
  const { resolve } = await resolveConfig({ configFile }, "serve");
  const generated = resolve.alias.find(({ find }) => find === "<sveltekit:generated>");

  // The dev server reads .svelte-kit/generated, with the settings that it was started with.
  expect(generated?.replacement).toMatch(/\/\.svelte-kit\/test\/generated\/dev$/);
});
