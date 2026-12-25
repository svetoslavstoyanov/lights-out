// Makes tokens.css from tokens.json: node packages/tokens/build.ts
import { readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";

type Mode = "light" | "dark";

/** All sizes are in pixels at the normal text size. */
export interface Tokens {
  /** Each colour is "#rrggbb", or a reference such as "{color.light.primary}". */
  color: Record<Mode, Record<string, string>>;
  spacing: { unit: number };
  corner: Record<string, number>;
  text: Record<string, { size: number; lineHeight: number }>;
}

/** Sizes follow the text size that a visitor chose in the browser. */
const rem = (pixels: number) => `${pixels / 16}rem`;

function colourLines(tokens: Tokens, mode: Mode): string[] {
  const colours = tokens.color[mode];
  return Object.entries(colours).map(([name, value]) => {
    if (/^#[0-9a-f]{6}$/i.test(value)) return `--${name}: ${value.toLowerCase()};`;

    const target = value.match(/^\{color\.(light|dark)\.([^.}]+)\}$/);
    if (target?.[1] !== mode || !Object.hasOwn(colours, target[2])) {
      throw new Error(`color.${mode}.${name} is not a colour or a known reference: ${value}`);
    }
    return `--${name}: var(--${target[2]});`;
  });
}

/** CSS variables for both modes. Colours have the names that shadcn-svelte uses. */
export function makeCss(tokens: Tokens): string {
  const { light, dark } = tokens.color;
  for (const name of Object.keys({ ...light, ...dark })) {
    if (!light[name] || !dark[name]) throw new Error(`The colour ${name} is missing in one mode`);
  }

  const root = [
    "color-scheme: light dark;",
    ...colourLines(tokens, "light"),
    `--spacing-unit: ${rem(tokens.spacing.unit)};`,
    ...Object.entries(tokens.corner).map(([name, size]) => `--corner-${name}: ${rem(size)};`),
    "--radius: var(--corner-lg);",
    ...Object.entries(tokens.text).flatMap(([name, { size, lineHeight }]) => [
      `--type-${name}: ${rem(size)};`,
      `--type-${name}-line: ${rem(lineHeight)};`,
    ]),
  ].map((line) => `  ${line}`);
  const darkRoot = colourLines(tokens, "dark").map((line) => `    ${line}`);

  return `/* Made from tokens.json by build.ts. Do not edit. */
:root {
${root.join("\n")}
}

@media (prefers-color-scheme: dark) {
  :root {
${darkRoot.join("\n")}
  }
}
`;
}

if (import.meta.main) {
  const tokens = JSON.parse(
    readFileSync(join(import.meta.dirname, "tokens.json"), "utf8"),
  ) as Tokens;
  writeFileSync(join(import.meta.dirname, "tokens.css"), makeCss(tokens));
}
