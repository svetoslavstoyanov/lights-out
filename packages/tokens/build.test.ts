import { readFileSync } from "node:fs";
import { join } from "node:path";
import { expect, it } from "vite-plus/test";
import { makeCss, type Tokens } from "./build.ts";

const small = (): Tokens => ({
  color: {
    light: { primary: "#112233", ring: "{color.light.primary}" },
    dark: { primary: "#aabbcc", ring: "{color.dark.primary}" },
  },
  spacing: { unit: 4 },
  corner: { sm: 2, lg: 6 },
  text: { sm: { size: 14, lineHeight: 20 } },
});

it("writes light colours, dark colours for the system's dark mode, and sizes in rem", () => {
  expect(makeCss(small())).toBe(`/* Made from tokens.json by build.ts. Do not edit. */
:root {
  color-scheme: light dark;
  --primary: #112233;
  --ring: var(--primary);
  --spacing-unit: 0.25rem;
  --corner-sm: 0.125rem;
  --corner-lg: 0.375rem;
  --radius: var(--corner-lg);
  --type-sm: 0.875rem;
  --type-sm-line: 1.25rem;
}

@media (prefers-color-scheme: dark) {
  :root {
    --primary: #aabbcc;
    --ring: var(--primary);
  }
}
`);
});

it("refuses a colour that is not #rrggbb", () => {
  const tokens = small();
  tokens.color.light.primary = "blue";
  expect(() => makeCss(tokens)).toThrow("color.light.primary");
});

it("refuses a reference to a colour that does not exist in the same mode", () => {
  for (const reference of ["{color.light.missing}", "{color.dark.primary}"]) {
    const tokens = small();
    tokens.color.light.ring = reference;
    expect(() => makeCss(tokens)).toThrow("color.light.ring");
  }
});

it("refuses modes with different colours", () => {
  const tokens = small();
  tokens.color.light.card = "#ffffff";
  expect(() => makeCss(tokens)).toThrow("card");
});

const read = (name: string) =>
  readFileSync(join(import.meta.dirname, name), "utf8").replaceAll("\r\n", "\n");

it("has made the committed tokens.css from the committed tokens.json", () => {
  expect(read("tokens.css")).toBe(makeCss(JSON.parse(read("tokens.json"))));
});
