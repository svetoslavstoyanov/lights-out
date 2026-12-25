import { spawnSync } from "node:child_process";
import {
  copyFileSync,
  globSync,
  mkdirSync,
  mkdtempSync,
  readFileSync,
  rmSync,
  symlinkSync,
  writeFileSync,
} from "node:fs";
import { tmpdir } from "node:os";
import { dirname, join } from "node:path";
import { afterAll, beforeAll, expect, it } from "vite-plus/test";

const root = join(import.meta.dirname, "..");

const publicExports = "public exports";
const noParent = "#lib/";
const notAPackage = "may not be imported";

/** Made-up files, with what the message must say. */
const wrong: [path: string, text: string, says: string][] = [
  ["apps/web/src/deep.ts", 'import "@lights-out/ui/src/status/index.ts";', publicExports],
  ["apps/web/src/part.ts", 'import "@lights-out/ui/status/parts.svelte";', publicExports],
  ["apps/web/src/package.ts", 'export * from "../../../packages/ui/src/status";', noParent],
  ["apps/web/src/api.ts", 'import type { A } from "../../api/openapi/v1.json";', noParent],
  ["apps/web/src/script.ts", 'export const a = import("../../../scripts/start.ts");', noParent],
  ["apps/web/src/test.ts", 'import "../../../tests/e2e/support/app.ts";', noParent],
  ["apps/web/src/hidden.ts", 'import "#lib/../../../../scripts/start.ts";', noParent],
  ["apps/web/src/name.ts", 'import "@lights-out/e2e";', notAPackage],
  ["packages/ui/src/sibling.ts", 'import "../../tokens/build.ts";', noParent],
  ["packages/ui/src/app.ts", 'import "../../../apps/web/src/lib/dates.ts";', noParent],
  ["packages/ui/src/name.ts", 'import "@lights-out/web";', notAPackage],
  ["scripts/package.ts", 'import "../packages/tokens/build.ts";', noParent],
  ["tests/e2e/browser/app.ts", 'import "../../../apps/web/src/lib/dates.ts";', publicExports],
  ["tests/e2e/browser/script.ts", 'import "../../../scripts/start.ts";', publicExports],
  ["tests/e2e/browser/deep.ts", 'import "@lights-out/ui/src/status/index.ts";', publicExports],
  [
    "apps/web/src/routes/module.svelte",
    '<script module lang="ts">\n  import "@lights-out/ui/src/status/index.ts";\n</script>\n\n<script lang="ts">\n  let a = 1;\n</script>\n\n{a}',
    publicExports,
  ],
  [
    "apps/web/src/routes/instance.svelte",
    '<script module lang="ts">\n  export const a = 1;\n</script>\n\n<script lang="ts">\n  import "../../../../packages/ui/src/status/index.ts";\n</script>\n\n{a}',
    noParent,
  ],
];

/** Everything that the packages offer today. */
const offered = globSync("packages/*/package.json", { cwd: root }).flatMap((path) => {
  const { name, exports } = JSON.parse(readFileSync(join(root, path), "utf8"));
  return Object.keys(exports).map((key) => join(name, key).replaceAll("\\", "/"));
});

const right: [path: string, imports: string[]][] = [
  [
    "apps/web/src/routes/right.ts",
    [...offered, "#lib/server/trace.ts", "./$types", "$app/env/private", "./+page.server.ts"],
  ],
  ["apps/web/src/routes/right.svelte", [...offered, "#lib/dates.ts", "$app/navigation"]],
  ["packages/ui/src/right.ts", ["#lib/status/index.ts", "./status/index.ts", "@lucide/svelte"]],
  ["scripts/right.ts", ["./settings.ts", "node:fs"]],
  ["tests/e2e/browser/right.ts", ["../support/app.ts", "@playwright/test"]],
];

// The linter runs once for all files, in a temporary copy of the folders with the real
// configuration, so that no made-up file is ever in this checkout.
let directory: string;
let found: { filename: string; code: string; help?: string }[];

beforeAll(() => {
  directory = mkdtempSync(join(tmpdir(), "lights-out-boundaries-"));
  const write = (path: string, text: string) => {
    mkdirSync(dirname(join(directory, path)), { recursive: true });
    writeFileSync(join(directory, path), `${text}\n`);
  };
  // Without .gitignore, the linter would also check all of node_modules.
  for (const name of [".gitignore", "package.json", "vite.config.ts"]) {
    copyFileSync(join(root, name), join(directory, name));
  }
  symlinkSync(join(root, "node_modules"), join(directory, "node_modules"), "junction");
  for (const [path, text] of wrong) write(path, text);
  for (const [path, imports] of right) {
    const text = imports.map((name) => `import ${JSON.stringify(name)};`).join("\n");
    write(path, path.endsWith(".svelte") ? `<script lang="ts">\n${text}\n</script>` : text);
  }

  const vp = join(root, "node_modules/vite-plus/bin/vp");
  const { stdout, stderr } = spawnSync(process.execPath, [vp, "lint", "--format=json"], {
    cwd: directory,
    encoding: "utf8",
    timeout: 20_000,
  });
  try {
    found = JSON.parse(stdout).diagnostics;
  } catch {
    throw new Error(`The linter did not run:\n${stdout}\n${stderr}`);
  }
}, 30_000);

afterAll(() => rmSync(directory, { recursive: true, force: true }));

const problems = (path: string) =>
  found.filter(
    ({ filename, code }) =>
      filename.replaceAll("\\", "/") === path && code.includes("no-restricted-imports"),
  );

it.each(wrong)("refuses the import in %s", (path, _text, says) => {
  expect(problems(path)).toEqual([
    expect.objectContaining({ help: expect.stringContaining(says) }),
  ]);
});

it.each(right)("allows the imports in %s", (path) => {
  expect(problems(path)).toEqual([]);
});
