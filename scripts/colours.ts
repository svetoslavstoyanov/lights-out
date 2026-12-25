// Finds colours written directly in components: node scripts/colours.ts
// Every colour comes from packages/tokens, so that light and dark mode and the contrast stay right.
//
// It reads the `.svelte` files of packages/ui and apps/web, and the class lists in the `.ts` files
// of packages/ui. It does not know what a string is for, so outside styles, `fill` and the like, the
// name of a colour alone, such as "red", is not found.
import { globSync, readFileSync } from "node:fs";
import { join } from "node:path";
import { parse } from "svelte/compiler";
import { runCommand } from "./programs.ts";
import { root } from "./settings.ts";

interface Found {
  file: string;
  line: number;
  colour: string;
}

/** A part of what Svelte's parser returns. Every other field may hold more nodes. */
interface Node {
  type: string;
  start: number;
  end: number;
  name?: string;
  property?: string;
  value?: unknown;
}

/**
 * How to read a text:
 * - `string`: classes or anything else, in which a colour's name may be a normal word
 * - `value`: a colour or another CSS value
 * - `style`: CSS declarations, as in the attribute `style`
 * - `words`: text for people, or an address such as "#add"
 */
type Kind = "string" | "value" | "style" | "words";

const names =
  "aliceblue antiquewhite aqua aquamarine azure beige bisque black blanchedalmond blue blueviolet brown burlywood cadetblue chartreuse chocolate coral cornflowerblue cornsilk crimson cyan darkblue darkcyan darkgoldenrod darkgray darkgreen darkgrey darkkhaki darkmagenta darkolivegreen darkorange darkorchid darkred darksalmon darkseagreen darkslateblue darkslategray darkslategrey darkturquoise darkviolet deeppink deepskyblue dimgray dimgrey dodgerblue firebrick floralwhite forestgreen fuchsia gainsboro ghostwhite gold goldenrod gray green greenyellow grey honeydew hotpink indianred indigo ivory khaki lavender lavenderblush lawngreen lemonchiffon lightblue lightcoral lightcyan lightgoldenrodyellow lightgray lightgreen lightgrey lightpink lightsalmon lightseagreen lightskyblue lightslategray lightslategrey lightsteelblue lightyellow lime limegreen linen magenta maroon mediumaquamarine mediumblue mediumorchid mediumpurple mediumseagreen mediumslateblue mediumspringgreen mediumturquoise mediumvioletred midnightblue mintcream mistyrose moccasin navajowhite navy oldlace olive olivedrab orange orangered orchid palegoldenrod palegreen paleturquoise palevioletred papayawhip peachpuff peru pink plum powderblue purple rebeccapurple red rosybrown royalblue saddlebrown salmon sandybrown seagreen seashell sienna silver skyblue slateblue slategray slategrey snow springgreen steelblue tan teal thistle tomato turquoise violet wheat white whitesmoke yellow yellowgreen";

/** Tailwind's own colours. Our theme removes them, so such a class has no effect. */
const palette =
  "(?:black|white|(?:red|orange|amber|yellow|lime|green|emerald|teal|cyan|sky|blue|indigo|violet|purple|fuchsia|pink|rose|slate|gray|zinc|neutral|stone|mauve|olive|mist|taupe)-\\d{2,3})";
const utilities =
  "(?:bg|text|border(?:-[trblxyse]|-b[se])?|divide|outline|ring|ring-offset|inset-ring|shadow|inset-shadow|text-shadow|drop-shadow|decoration|accent|caret|fill|stroke|from|via|to|placeholder|scrollbar-(?:thumb|track))";

// Colours that are made from a token, as in `oklch(from var(--ring) l c h)`, are fine.
const direct = [
  "#(?:[\\da-f]{8}|[\\da-f]{6}|[\\da-f]{3,4})(?![\\w-])",
  "(?<![a-z\\d-])(?:rgba?|hsla?|hwb|lab|lch|oklab|oklch|color|device-cmyk)\\((?![\\s_]*from[\\s_]+var\\()(?:[^()]|\\([^()]*\\))*\\)?",
  `(?<![\\w-])(?:${utilities}|--color)-${palette}(?![\\w-])`,
].join("|");
const named = `(?<![\\w.#=-])(?:${names.replaceAll(" ", "|")})(?![\\w.(-])`;

const directColours = new RegExp(direct, "gi");
const allColours = new RegExp(`${direct}|${named}`, "gi");

const colourProperty =
  /^--|color|background|border|outline|fill|stroke|shadow|filter|rule|decoration|emphasis|mask/i;
const colourAttribute = /^(?:fill|stroke|bgcolor|.*colou?r)$/i;
const wordAttribute = /^(?:href|.*:href|id|for|name|title|alt|label|placeholder|aria-.*)$/i;

/** Replaces what matches with spaces, so that the rest keeps its place. */
const blank = (text: string, pattern: RegExp) =>
  text.replace(pattern, (match) => " ".repeat(match.length));

interface Place {
  at: number;
  length: number;
}

/** Where the pattern matches in a part of a text that starts at `from`. */
const matches = (pattern: RegExp, part: string, from = 0): Place[] =>
  [...part.matchAll(pattern)].map((match) => ({ at: from + match.index, length: match[0].length }));

const inValue = (value: string, from = 0) =>
  matches(allColours, blank(value, /url\([^)]*\)|"[^"]*"|'[^']*'/gi), from);

function search(text: string, kind: Kind): Place[] {
  if (kind === "words") return [];
  if (kind === "value") return inValue(text);
  if (kind === "style" && text.includes(":")) {
    return [...text.matchAll(/([\w-]+)\s*:([^;]*)/g)].flatMap((match) =>
      colourProperty.test(match[1]!)
        ? inValue(match[2]!, match.index + match[0].length - match[2]!.length)
        : [],
    );
  }
  if (kind === "style") return inValue(text);

  // In a class, "_" stands for a space. Only an arbitrary value, in brackets, has CSS.
  const brackets = [...text.matchAll(/\[[^\s]*\]/g)].flatMap((match) =>
    inValue(match[0].replaceAll("_", " "), match.index),
  );
  const outside = matches(directColours, blank(text, /url\([^)]*\)|\[[^\s]*\]/gi));
  return [...brackets, ...outside].toSorted((a, b) => a.at - b.at);
}

/** Every colour written directly in a Svelte or TypeScript file, in the order of the file. */
export function findColours(file: string, code: string): Found[] {
  // Svelte's parser reads TypeScript too. On the first line, the tag moves nothing to another line.
  const source = file.endsWith(".ts") ? `<script lang="ts">${code}</script>` : code;
  const places = new Map<number, number>();
  const check = (start: number, end: number, kind: Kind) => {
    for (const { at, length } of search(source.slice(start, end), kind)) {
      places.set(start + at, length);
    }
  };

  const visit = (value: unknown, kind: Kind, inAttribute = false): void => {
    if (typeof value !== "object" || value === null) return;
    if (Array.isArray(value)) {
      for (const one of value) visit(one, kind, inAttribute);
      return;
    }
    const node = value as Node;
    const { type, start, end, name = "" } = node;

    if (type === "Attribute") {
      const inside =
        name === "style"
          ? "style"
          : colourAttribute.test(name)
            ? "value"
            : wordAttribute.test(name)
              ? "words"
              : "string";
      return visit(node.value, inside, true);
    }
    if (type === "StyleDirective") {
      return visit(node.value, colourProperty.test(name) ? "value" : "string", true);
    }
    if (type === "Declaration") {
      const from = start + node.property!.length;
      if (colourProperty.test(node.property!)) check(from, end, "value");
      return;
    }
    if (type === "Atrule" && name === "apply") return check(start, end, "string");
    if (type === "ClassDirective") check(start, end, "string");
    // Text outside an attribute is what visitors read.
    if (type === "Text" && inAttribute) check(start, end, kind);
    if (type === "Literal" && typeof node.value === "string") check(start + 1, end - 1, kind);
    if (type === "TemplateElement") check(start, end, kind);
    // The content of an element or a snippet starts anew.
    const fragment = type === "Fragment";
    for (const child of Object.values(node)) {
      visit(child, fragment ? "string" : kind, !fragment && inAttribute);
    }
  };
  visit(parse(source, { modern: true, filename: file }), "string");

  return [...places]
    .toSorted(([a], [b]) => a - b)
    .map(([at, length]) => ({
      file,
      line: source.slice(0, at).split("\n").length,
      colour: source.slice(at, at + length),
    }));
}

if (import.meta.main) {
  await runCommand(async () => {
    const files = globSync(["{packages/ui,apps/web}/src/**/*.svelte", "packages/ui/src/**/*.ts"], {
      cwd: root,
    }).filter((file) => !file.endsWith(".test.ts"));
    // Without any file, the check would always pass.
    if (files.length === 0) throw new Error("There are no components to check.");

    const found = files
      .toSorted()
      .flatMap((file) => findColours(file, readFileSync(join(root, file), "utf8")));
    if (found.length === 0) return;
    throw new Error(
      [
        "These colours are written directly in a component:",
        ...found.map(({ file, line, colour }) => `  ${file}:${line}  ${colour}`),
        'Use a design token instead, such as "bg-primary" or "var(--primary)". They are in packages/tokens/tokens.json.',
      ].join("\n"),
    );
  });
}
