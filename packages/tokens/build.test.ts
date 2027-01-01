import { readFileSync } from "node:fs";
import { join } from "node:path";
import { expect, it } from "vite-plus/test";
import { makeCss, type Tokens } from "./build.ts";

const small = (): Tokens => ({
  color: { primary: "#112233", ring: "{color.primary}" },
  spacing: { unit: 4 },
  corner: { sm: 2, lg: 6 },
  text: { sm: { size: 14, lineHeight: 20 } },
});

it("writes one dark set of colours and sizes in rem, whatever the device prefers", () => {
  expect(makeCss(small())).toBe(`/* Made from tokens.json by build.ts. Do not edit. */
:root {
  color-scheme: dark;
  --primary: #112233;
  --ring: var(--primary);
  --spacing-unit: 0.25rem;
  --corner-sm: 0.125rem;
  --corner-lg: 0.375rem;
  --radius: var(--corner-lg);
  --type-sm: 0.875rem;
  --type-sm-line: 1.25rem;
}
`);
});

it("refuses a colour that is not #rrggbb", () => {
  const tokens = small();
  tokens.color.primary = "blue";
  expect(() => makeCss(tokens)).toThrow("color.primary");
});

it("refuses a reference to a colour that does not exist", () => {
  for (const reference of ["{color.missing}", "{color.dark.primary}"]) {
    const tokens = small();
    tokens.color.ring = reference;
    expect(() => makeCss(tokens)).toThrow("color.ring");
  }
});

const read = (name: string) =>
  readFileSync(join(import.meta.dirname, name), "utf8").replaceAll("\r\n", "\n");

it("has made the committed tokens.css from the committed tokens.json", () => {
  expect(read("tokens.css")).toBe(makeCss(JSON.parse(read("tokens.json"))));
});
