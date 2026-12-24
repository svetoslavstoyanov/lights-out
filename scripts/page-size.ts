// Checks how much each page downloads: node scripts/page-size.ts
// It reads the production build in apps/web, so build the web app first. It needs no settings and
// no running server.
//
// What counts is a first visit, with the sizes that the server sends to current browsers:
// - The scripts and styles that SvelteKit loads for the page, compressed with Brotli.
// - Images and other files that these import, as if the page always shows them.
// - Every font of its styles, except those only for other letters than basic Latin. This is too much
//   when a page does not use a font, and too little when its text has other letters, as in "Š".
// What the build cannot tell is missing: the HTML with its data, files in `static`, scripts that load
// later, and about 0.3 KB of headers for each file.
import { existsSync, readFileSync, statSync } from "node:fs";
import { basename, join } from "node:path";
import { pathToFileURL } from "node:url";
import { runCommand } from "./programs.ts";
import { root } from "./settings.ts";

/** For menu and data pages, in KB of 1000 bytes: specs/001-project-setup/plan.md, "Performance limits". */
const limits = { script: 150, total: 500 };

interface File {
  file: string;
  size: number;
}

interface Page {
  /** The route, such as `/status`. */
  id: string;
  files: File[];
  /** The bytes of JavaScript, and of everything. */
  script: number;
  total: number;
}

/** The numbers of the Svelte files that make a page. Lists may have gaps. */
interface Nodes {
  layouts: (number | undefined)[];
  errors: (number | undefined)[];
  leaf: number;
}

/** The parts of SvelteKit's list of routes that are needed here. An endpoint has no page. */
interface Routes {
  client: { imports: string[] };
  routes: { id: string; page: Nodes | null }[];
}

/** A file that Vite has written, with what it needs. */
interface Chunk {
  file: string;
  name?: string;
  imports?: string[];
  css?: string[];
  assets?: string[];
}

const isScript = ({ file }: File) => file.endsWith(".js");
const add = (files: File[]) => files.reduce((sum, { size }) => sum + size, 0);
const toKB = (bytes: number) => `${(bytes / 1000).toFixed(1)} KB`;

/** Whether a `unicode-range` has one of the characters from space to "~". */
const hasBasicLatin = (range: string) =>
  [...range.matchAll(/U\+([\da-f?]+)(?:-([\da-f]+))?/gi)].some(([, from = "", to = from]) => {
    const first = Number.parseInt(from.replaceAll("?", "0"), 16);
    const last = Number.parseInt(to.replaceAll("?", "f"), 16);
    return first <= 0x7e && last >= 0x20;
  });

/** The names of the fonts that a browser loads only for other letters than basic Latin. */
function findOtherFonts(css: string): Set<string> {
  const basic = new Set<string>();
  const other = new Set<string>();
  for (const [face] of css.matchAll(/@font-face\s*\{[^}]*\}/g)) {
    const range = /unicode-range:([^;}]+)/.exec(face)?.[1];
    const names = range === undefined || hasBasicLatin(range) ? basic : other;
    for (const [, url] of face.matchAll(/url\(["']?([^"')]+)/g)) names.add(basename(url!));
  }
  return other.difference(basic);
}

/** Measures every page of the build in the folder of the web app. */
export async function measurePages(web: string): Promise<Page[]> {
  const output = join(web, ".svelte-kit/output");
  const client = join(web, "build/client");
  // Unlike the list in `build`, this one also has the pages that are written during the build.
  const routesFile = join(output, "server/manifest-full.js");
  if (!existsSync(routesFile) || !existsSync(client)) {
    throw new Error("There is no production build. Build the web app first.");
  }
  const { manifest } = (await import(pathToFileURL(routesFile).href)) as { manifest: Routes };
  const chunks = JSON.parse(
    readFileSync(join(output, "client/.vite/manifest.json"), "utf8"),
  ) as Record<string, Chunk>;

  const measure = (file: string): File => {
    const path = join(client, file);
    // The server sends a file as it is when the build made no compressed copy, for example of fonts.
    return { file, size: statSync(existsSync(`${path}.br`) ? `${path}.br` : path).size };
  };

  // Without an error, a page would look smaller after an update that changes how builds are described.
  const find = (value: string, key: "file" | "name"): Chunk => {
    const chunk = Object.values(chunks).find((one) => one[key] === value);
    if (!chunk) throw new Error(`The production build does not describe ${value}.`);
    return chunk;
  };

  const measurePage = (id: string, { layouts, errors, leaf }: Nodes): Page => {
    const around = new Set([...layouts, ...errors].map((node) => `nodes/${node}`));
    const needed = new Set([
      ...manifest.client.imports.map((file) => find(file, "file")),
      // A layout that only loads data on the server has no file here.
      ...Object.values(chunks).filter(({ name }) => around.has(name ?? "")),
      find(`nodes/${leaf}`, "name"),
    ]);
    // A set also visits what is added on the way.
    for (const { imports = [] } of needed) for (const key of imports) needed.add(chunks[key]!);

    const all = [...needed];
    const styles = all.flatMap(({ css = [] }) => css);
    const css = styles.map((file) => readFileSync(join(client, file), "utf8")).join("\n");
    const otherFonts = findOtherFonts(css);
    const assets = all
      .flatMap(({ assets: found = [] }) => found)
      .filter((file) => !otherFonts.has(basename(file)));

    const files = [...new Set([...all.map(({ file }) => file), ...styles, ...assets])].map(measure);
    return { id, files, script: add(files.filter(isScript)), total: add(files) };
  };

  const pages = manifest.routes.flatMap(({ id, page }) => (page ? [measurePage(id, page)] : []));
  if (pages.length === 0) throw new Error("The production build has no pages.");
  return pages;
}

export const describePage = ({ id, script, total }: Page) =>
  `${id}: ${toKB(script)} JavaScript, ${toKB(total)} in total`;

/** One message for each limit that the page breaks. */
export function findProblems({ id, files, script, total }: Page): string[] {
  const check = (size: number, limit: number, what: string, counted: File[]) => {
    if (size <= limit * 1000) return [];
    const largest = counted.toSorted((a, b) => b.size - a.size).slice(0, 5);
    return [
      [
        `${id} downloads ${toKB(size)} ${what}. The limit is ${limit} KB. Largest files:`,
        ...largest.map((file) => `  ${toKB(file.size)}  ${file.file}`),
      ].join("\n"),
    ];
  };
  return [
    ...check(script, limits.script, "of JavaScript", files.filter(isScript)),
    ...check(total, limits.total, "in total", files),
  ];
}

if (import.meta.main) {
  await runCommand(async () => {
    const pages = await measurePages(join(root, "apps/web"));
    for (const page of pages) console.log(describePage(page));
    const problems = pages.flatMap(findProblems);
    if (problems.length > 0) throw new Error(problems.join("\n"));
  });
}
