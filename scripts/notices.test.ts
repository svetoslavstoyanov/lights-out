import { mkdirSync, mkdtempSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { dirname, join } from "node:path";
import { afterEach, beforeEach, expect, it } from "vite-plus/test";
import { makeNotices } from "./notices.ts";

let project: string;

function write(path: string, content: string): void {
  const file = join(project, path);
  mkdirSync(dirname(file), { recursive: true });
  writeFileSync(file, content);
}

function install(folder: string, name: string, files: Record<string, string>): void {
  const path = `${folder}/node_modules/${name}`;
  write(`${path}/package.json`, JSON.stringify({ name, version: "1.2.3", license: "MIT" }));
  for (const [file, content] of Object.entries(files)) write(`${path}/${file}`, content);
}

/** The notices for a build of these files of the project. */
const notices = (...modules: string[]) =>
  makeNotices(
    project,
    modules.map((id) => (id.startsWith("\0") ? id : join(project, id))),
  );

beforeEach(() => {
  project = mkdtempSync(join(tmpdir(), "lights-out-notices-"));
});
afterEach(() => rmSync(project, { recursive: true }));

it("has the licence of each package once, in the same order and form on every system", () => {
  install("", "zebra", { LICENSE: "Copyright Zoë\r\n\r\nPermission\r\n" });
  install("", "@some/ant", { "LICENSE.md": "Copyright Ant" });
  const modules = [
    "node_modules/zebra/a.js",
    "node_modules/@some/ant/b.js",
    "node_modules/zebra/c.js",
  ];

  const text = notices(...modules);

  expect(text).toMatch(
    /@some\/ant 1\.2\.3 \(MIT\)\n=+\n\nCopyright Ant\n\n=+\nzebra 1\.2\.3 \(MIT\)\n=+\n\nCopyright Zoë\n\nPermission\n$/,
  );
  expect(text.match(/Copyright Zoë/g)).toHaveLength(1);
  expect(notices(...modules.toReversed())).toBe(text);
});

// The server sends no character set for text files, so a browser would guess a wrong one.
it("starts with the mark that tells a browser to read it as UTF-8", () => {
  expect(notices().startsWith("\uFEFF")).toBe(true);
});

it("fails for a package without a licence text", () => {
  install("", "silent", {});

  expect(() => notices("node_modules/silent/index.js")).toThrow(/silent .*has no licence text/);
});

it("has the licence of code that a package adapted from another project", () => {
  install("", "zebra", {
    LICENSE: "Copyright Zebra",
    "a.js": "// Adapted from https://github.com/someone/tiny.js\n",
    "b.js": "// adapted from https://github.com/someone/tiny.js/blob/main/index.js\n",
  });
  const modules = ["node_modules/zebra/a.js", "node_modules/zebra/b.js"];

  expect(() => notices(...modules)).toThrow(/scripts\/licences\/tiny\.js\.txt/);

  write("scripts/licences/tiny.js.txt", "Copyright Tiny\n");

  const text = notices(...modules);
  expect(text).toMatch(/\ntiny\.js, adapted in zebra 1\.2\.3 \(MIT\)\n=+\n\nCopyright Tiny\n/);
  expect(text.match(/Copyright Tiny/g)).toHaveLength(1);
});

it("fails for code of an unknown tool", () => {
  expect(() => notices("\0other/helper.js")).toThrow(/other\/helper\.js/);
});

it("needs no notice for our own files", () => {
  write("packages/ui/src/styles.css", '@import "./more.css";');
  write("packages/ui/src/more.css", '@import "@lights-out/tokens/tokens.css";');

  const own = notices("apps/web/src/routes/+page.svelte", "packages/ui/src/styles.css");

  expect(own).toBe(notices());
});

it("knows the packages whose code is copied into our files", () => {
  install("apps/web", "@inlang/paraglide-js", { LICENSE: "Copyright Paraglide" });
  install("packages/api-client", "@hey-api/openapi-ts", { LICENSE: "Copyright Hey API" });

  const text = notices(
    "apps/web/src/lib/paraglide/runtime.js",
    "packages/api-client/src/generated/client/client.gen.ts",
  );

  expect(text).toContain("Copyright Paraglide");
  expect(text).toContain("Copyright Hey API");
});

it("knows the packages that our styles import", () => {
  install("packages/ui", "styles-kit", { LICENSE: "Copyright Styles" });
  install("packages/ui", "@fontsource-variable/some-font", { LICENSE: "Copyright Font" });
  write("packages/ui/src/styles.css", '@import "styles-kit/base.css";\n@import "./more.css";');
  write("packages/ui/src/more.css", '@import "@fontsource-variable/some-font/index.css";');
  write("apps/web/static/licences/some-font.txt", "Copyright Font");

  const text = notices("packages/ui/src/styles.css");

  expect(text).toContain("Copyright Styles");
  // Fonts have files of their own.
  expect(text).toMatch(/@fontsource-variable\/some-font.*\/licences\/some-font\.txt/);
  expect(text).not.toContain("Copyright Font");

  rmSync(join(project, "apps/web/static/licences/some-font.txt"));
  expect(() => notices("packages/ui/src/styles.css")).toThrow(/some-font\.txt/);
});

it("takes only the part about Vite and Rolldown from the licence of Vite+", () => {
  const line = "-".repeat(39);
  install("apps/web", "vite", {
    LICENSE: `# Vite-Plus core license
Copyright Plus

# Bundled dependencies:
## rolldown
License: MIT

> Copyright Rolldown
> 
> Permission

${line}

## tsdown
License: MIT

> Copyright Tsdown

${line}

## vite
License: MIT

> Copyright Vite
> 
> # Licenses of bundled dependencies
> > Copyright Other
`,
  });

  const text = notices("\0vite/preload-helper.js", "\0rolldown/runtime.js");

  expect(text).toMatch(/\nrolldown.*\n=+\n\nCopyright Rolldown\n\nPermission\n/);
  expect(text).toMatch(/\nvite.*\n=+\n\nCopyright Vite\n$/);
  expect(text).not.toMatch(/Tsdown|Other/);
});
