// Makes tokens.css from tokens.json: node packages/tokens/build.ts
import { readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";

/** All sizes are in pixels at the normal text size. */
export interface Tokens {
  /** Each colour is "#rrggbb", or a reference such as "{color.primary}". There is one dark set. */
  color: Record<string, string>;
  spacing: { unit: number };
  corner: Record<string, number>;
  text: Record<string, { size: number; lineHeight: number }>;
}

/** Sizes follow the text size that a visitor chose in the browser. */
const rem = (pixels: number) => `${pixels / 16}rem`;

function colourLines(colours: Tokens["color"]): string[] {
  return Object.entries(colours).map(([name, value]) => {
    if (/^#[0-9a-f]{6}$/i.test(value)) return `--${name}: ${value.toLowerCase()};`;

    const target = value.match(/^\{color\.([^.}]+)\}$/)?.[1];
    if (!target || !Object.hasOwn(colours, target)) {
      throw new Error(`color.${name} is not a colour or a known reference: ${value}`);
    }
    return `--${name}: var(--${target});`;
  });
}

/** CSS variables for the one dark look. Colours have the names that shadcn-svelte uses, and more. */
export function makeCss(tokens: Tokens): string {
  const root = [
    // Also what the browser draws itself, such as scroll bars.
    "color-scheme: dark;",
    ...colourLines(tokens.color),
    `--spacing-unit: ${rem(tokens.spacing.unit)};`,
    ...Object.entries(tokens.corner).map(([name, size]) => `--corner-${name}: ${rem(size)};`),
    "--radius: var(--corner-lg);",
    ...Object.entries(tokens.text).flatMap(([name, { size, lineHeight }]) => [
      `--type-${name}: ${rem(size)};`,
      `--type-${name}-line: ${rem(lineHeight)};`,
    ]),
  ].map((line) => `  ${line}`);

  return `/* Made from tokens.json by build.ts. Do not edit. */
:root {
${root.join("\n")}
}
`;
}

if (import.meta.main) {
  const tokens = JSON.parse(
    readFileSync(join(import.meta.dirname, "tokens.json"), "utf8"),
  ) as Tokens;
  writeFileSync(join(import.meta.dirname, "tokens.css"), makeCss(tokens));
}
