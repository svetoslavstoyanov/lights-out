import { mkdirSync, mkdtempSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { dirname, join } from "node:path";
import { afterEach, beforeEach, expect, it } from "vite-plus/test";
import { describePage, findProblems, measurePages } from "./page-size.ts";

let web: string;

function write(file: string, content: string | number) {
  const path = join(web, file);
  mkdirSync(dirname(path), { recursive: true });
  writeFileSync(path, typeof content === "number" ? "x".repeat(content) : content);
}

/** A file as the server has it. Those that do not get smaller have no compressed copy. */
function writeServed(file: string, content: string | number, compressed?: number) {
  write(`build/client/${file}`, content);
  if (compressed !== undefined) write(`build/client/${file}.br`, compressed);
}

const writeRoutes = (routes: string) =>
  write(
    ".svelte-kit/output/server/manifest-full.js",
    `export const manifest = { client: { imports: ["start.js", "shared.js"] }, routes: [${routes}] };`,
  );

const writeChunks = (chunks: object) =>
  write(".svelte-kit/output/client/.vite/manifest.json", JSON.stringify(chunks));

const face = (file: string, range = "") =>
  `@font-face{font-family:A;src:url(./${file})format("woff2");${range}}`;

// Two pages in one layout, the way SvelteKit and Vite describe them.
beforeEach(() => {
  web = mkdtempSync(join(tmpdir(), "page-size-"));
  write("package.json", '{ "type": "module" }');
  writeRoutes(`
    { id: "/", page: { layouts: [0], errors: [1], leaf: 2 } },
    { id: "/laps", page: { layouts: [0, ,], errors: [1, ,], leaf: 3 } },
    { id: "/robots", page: null },
  `);
  writeChunks({
    start: { name: "entry/start", file: "start.js" },
    "_shared.js": { file: "shared.js" },
    layout: { name: "nodes/0", file: "0.js", imports: ["_shared.js"], css: ["0.css"] },
    error: { name: "nodes/1", file: "1.js" },
    home: { name: "nodes/2", file: "2.js", imports: ["_shared.js"] },
    laps: { name: "nodes/3", file: "3.js", imports: ["_table.js"], dynamicImports: ["later"] },
    "_table.js": { file: "table.js", imports: ["_shared.js"], assets: ["flag.png"] },
    later: { file: "later.js" },
  });
  writeServed("start.js", 90, 10);
  writeServed("shared.js", 900, 100);
  writeServed("0.js", 90, 20);
  writeServed("0.css", 90, 5);
  writeServed("1.js", 90, 30);
  writeServed("2.js", 90, 40);
  writeServed("3.js", 90, 50);
  writeServed("table.js", 900, 200);
  writeServed("flag.png", 1000);
  writeServed("later.js", 900, 300);
});

afterEach(() => rmSync(web, { recursive: true }));

it("adds up the compressed files of every page, each file once", async () => {
  const pages = await measurePages(web);

  expect(pages.map(({ id, script, total }) => ({ id, script, total }))).toEqual([
    { id: "/", script: 200, total: 205 },
    { id: "/laps", script: 410, total: 1415 },
  ]);
});

it("leaves out only the fonts that are all for other letters than the basic Latin ones", async () => {
  const fonts = {
    "latin.woff2": 1000,
    "digits.woff2": 2000,
    "every-letter.woff2": 4000,
    "cyrillic.woff2": 8000,
  };
  writeChunks({
    start: { name: "entry/start", file: "start.js" },
    "_shared.js": { file: "shared.js" },
    layout: { name: "nodes/0", file: "0.js", css: ["0.css"], assets: Object.keys(fonts) },
    error: { name: "nodes/1", file: "1.js" },
    home: { name: "nodes/2", file: "2.js" },
  });
  writeRoutes(`{ id: "/", page: { layouts: [0], errors: [1], leaf: 2 } }`);
  for (const [file, size] of Object.entries(fonts)) writeServed(file, size);
  const css = [
    face("latin.woff2", "unicode-range:U+??,U+131"),
    face("digits.woff2", "unicode-range: U+0400-045F, U+0030-0039"),
    face("every-letter.woff2"),
    face("cyrillic.woff2", "unicode-range:U+301,U+400-45F"),
  ];
  writeServed("0.css", css.join(""), 5);

  const [page] = await measurePages(web);

  expect(page!.total).toBe(200 + 5 + 7000);
});

it("asks for a build when there is none", async () => {
  rmSync(join(web, ".svelte-kit"), { recursive: true });

  await expect(measurePages(web)).rejects.toThrow("Build the web app first");
});

it("fails when the build has no pages, because then nothing was checked", async () => {
  writeRoutes("");

  await expect(measurePages(web)).rejects.toThrow("no pages");
});

it.each([
  { missing: "start.js", chunks: { "_shared.js": { file: "shared.js" } } },
  {
    missing: "nodes/2",
    chunks: { start: { file: "start.js" }, "_shared.js": { file: "shared.js" } },
  },
])("fails when the build does not say what $missing needs", async ({ missing, chunks }) => {
  writeChunks(chunks);

  await expect(measurePages(web)).rejects.toThrow(missing);
});

const page = (sizes: Record<string, number>) => {
  const files = Object.entries(sizes).map(([file, size]) => ({ file, size }));
  const add = (list: typeof files) => list.reduce((sum, { size }) => sum + size, 0);
  return {
    id: "/laps",
    files,
    script: add(files.filter(({ file }) => file.endsWith(".js"))),
    total: add(files),
  };
};

it("describes a page in one line", () => {
  expect(describePage(page({ "a.js": 42_689, "a.css": 3_870 }))).toBe(
    "/laps: 42.7 KB JavaScript, 46.6 KB in total",
  );
});

it("accepts a page that is exactly at both limits", () => {
  expect(findProblems(page({ "a.js": 150_000, "a.woff2": 350_000 }))).toEqual([]);
});

it("names the page, its size, the limit and the largest scripts when it has too much JavaScript", () => {
  const sizes = { "small.js": 1_000, "big.js": 100_000, "bigger.js": 120_000, "a.woff2": 200_000 };

  expect(findProblems(page(sizes))).toEqual([
    [
      "/laps downloads 221.0 KB of JavaScript. The limit is 150 KB. Largest files:",
      "  120.0 KB  bigger.js",
      "  100.0 KB  big.js",
      "  1.0 KB  small.js",
    ].join("\n"),
  ]);
});

it("names the five largest files of any kind when a page is too large in total", () => {
  const sizes = {
    "a.js": 1,
    "b.js": 2,
    "c.css": 3_000,
    "d.js": 4_000,
    "e.png": 500_000,
    "f.js": 5,
  };

  const [problem, ...others] = findProblems(page(sizes));

  expect(others).toEqual([]);
  expect(problem).toContain("/laps downloads 507.0 KB in total. The limit is 500 KB.");
  expect(
    problem!
      .split("\n")
      .slice(1)
      .map((line) => line.split("  ").at(-1)),
  ).toEqual(["e.png", "d.js", "c.css", "f.js", "b.js"]);
});
