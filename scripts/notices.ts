// Writes the licences of all code that the browser receives: node scripts/notices.ts
// It reads the list of files in the production build of apps/web, so build the web app first.
// `vp run generate` does both.
import { existsSync, readdirSync, readFileSync, writeFileSync } from "node:fs";
import { findPackageJSON } from "node:module";
import { dirname, join, relative } from "node:path";
import { runCommand } from "./programs.ts";
import { root } from "./settings.ts";

/** Tools that write their own code into ours, and where they are installed. */
const copied = [
  { files: "apps/web/src/lib/paraglide/", tool: "apps/web/node_modules/@inlang/paraglide-js" },
  {
    files: "packages/api-client/src/generated/",
    tool: "packages/api-client/node_modules/@hey-api/openapi-ts",
  },
];

/** How a package names the project from which it adapted a few lines, in a comment. */
const adapted = /adapted from https:\/\/github\.com\/(?:[\w.-]+\/)?([\w.-]+)/gi;

/** Code that Vite adds by itself. Vite+ contains both tools, with their licences in its own. */
const bundlers = ["vite", "rolldown"];
const vite = "apps/web/node_modules/vite";

const read = (file: string) => readFileSync(file, "utf8").replaceAll("\r\n", "\n");

/** The folders of the packages that a style sheet imports, also through others of our own. */
function findStylePackages(file: string): string[] {
  return [...read(file).matchAll(/@(?:import|plugin)\s+["']([^"']+)["']/g)].flatMap(([, name]) => {
    if (name!.startsWith(".")) return findStylePackages(join(dirname(file), name!));
    if (name!.startsWith("@lights-out/")) return [];
    const description = findPackageJSON(name!, file);
    if (!description) throw new Error(`${file} imports ${name}, which is not installed.`);
    return [dirname(description)];
  });
}

/** The licence of one tool inside the licence of Vite+, where it is a quote below its name. */
function readBundler(licence: string, name: string): string {
  const quote = licence.split(`\n## ${name}\n`)[1]?.split(/\n(?!>)(?:-{3,}|## )/)[0];
  return (quote ?? "")
    .split("\n")
    .filter((line) => line.startsWith(">"))
    .map((line) => line.replace(/^> ?/, ""))
    .join("\n")
    .split("# Licenses of bundled dependencies")[0]!;
}

/** The name of an installed package, with its version and licence, and the text of the licence. */
function describe(folder: string) {
  const { name, version, license } = JSON.parse(read(join(folder, "package.json")));
  const file = readdirSync(folder).find((one) => /^(licen[cs]e|copying)/i.test(one));
  const licence = file ? read(join(folder, file)) : "";
  return { name: name as string, title: `${name} ${version} (${license})`, licence };
}

/** The licences of all packages with code or fonts in a build of these files. */
export function makeNotices(project: string, modules: string[]): string {
  const notices = new Map<string, string>();
  const add = (title: string, licence: string) => {
    if (!licence.trim()) throw new Error(`${title} has no licence text.`);
    notices.set(title, licence.trim());
  };

  const folders = new Set<string>();
  const tools = new Set<string>();
  for (const id of modules) {
    if (id.startsWith("\0")) {
      const tool = bundlers.find((name) => id.startsWith(`\0${name}/`));
      if (!tool) throw new Error(`Nobody knows the licence of this code: ${id.slice(1)}`);
      tools.add(tool);
      continue;
    }
    const file = id.replace(/\?.*$/, "");
    const path = relative(project, file).replaceAll("\\", "/");
    const [, folder] = /^(.*\bnode_modules\/(?:@[^/]+\/)?[^/]+)\//.exec(path) ?? [];
    const source = copied.find(({ files }) => path.startsWith(files));
    if (folder) {
      folders.add(join(project, folder));
      const code = existsSync(file) ? read(file) : "";
      for (const [, name] of code.matchAll(adapted)) {
        const { title } = describe(join(project, folder));
        const text = `scripts/licences/${name}.txt`;
        if (!existsSync(join(project, text))) {
          throw new Error(`${title} has code from ${name}. Put the licence of ${name} in ${text}.`);
        }
        add(`${name}, adapted in ${title}`, read(join(project, text)));
      }
    } else if (source) folders.add(join(project, source.tool));
    else if (path.endsWith(".css")) for (const one of findStylePackages(file)) folders.add(one);
  }

  const fonts = new Set<string>();
  for (const folder of folders) {
    const { name, title, licence } = describe(folder);
    if (!name.startsWith("@fontsource")) {
      add(title, licence);
      continue;
    }
    const served = `/licences/${name.split("/")[1]}.txt`;
    if (!existsSync(join(project, "apps/web/static", served))) {
      throw new Error(`${name} needs its licence in apps/web/static${served}.`);
    }
    fonts.add(`${title}: ${served}`);
  }
  if (tools.size > 0) {
    const { title, licence } = describe(join(project, vite));
    for (const tool of tools) add(`${tool}, from ${title}`, readBundler(licence, tool));
  }

  const line = "=".repeat(80);
  // The mark at the start makes a browser read the file as UTF-8, because the server sends no
  // character set. The order does not depend on the language of the system.
  return `\uFEFF${[
    "This app contains code and fonts that other people made. These are their licences.",
    ...(fonts.size > 0
      ? [
          `The licences of the fonts are in files of their own:\n\n${[...fonts].toSorted().join("\n")}`,
        ]
      : []),
    ...[...notices]
      .toSorted(([a], [b]) => (a < b ? -1 : 1))
      .map(([title, licence]) => `${line}\n${title}\n${line}\n\n${licence}`),
  ].join("\n\n")}\n`;
}

if (import.meta.main) {
  await runCommand(async () => {
    const list = join(root, "apps/web/.svelte-kit/output/client/.vite/modules.json");
    if (!existsSync(list)) {
      throw new Error("There is no production build. Build the web app first.");
    }
    // Served at `/licences/third-party.txt`.
    writeFileSync(
      join(root, "apps/web/static/licences/third-party.txt"),
      makeNotices(root, JSON.parse(read(list)) as string[]),
    );
  });
}
