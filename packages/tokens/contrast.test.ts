import { describe, expect, it } from "vite-plus/test";
import tokens from "./tokens.json" with { type: "json" };

type Colours = Record<string, string>;

const parts = (hex: string) => [1, 3, 5].map((at) => parseInt(hex.slice(at, at + 2), 16));

/** `share` of a colour painted over another one, as in the class `bg-primary/80`. */
const mix = (top: number[], share: number, under: number[]) =>
  top.map((part, i) => part * share + under[i] * (1 - share));

/** https://www.w3.org/TR/WCAG22/#dfn-relative-luminance */
function luminance(rgb: number[]): number {
  const [r, g, b] = rgb.map((part) => {
    const value = part / 255;
    return value <= 0.04045 ? value / 12.92 : ((value + 0.055) / 1.055) ** 2.4;
  });
  return 0.2126 * r + 0.7152 * g + 0.0722 * b;
}

/** https://www.w3.org/TR/WCAG22/#dfn-contrast-ratio */
function contrast(a: number[], b: number[]): number {
  const [low, high] = [luminance(a), luminance(b)].toSorted((x, y) => x - y);
  return (high + 0.05) / (low + 0.05);
}

// Places where text and controls stand on the page itself.
const pages = ["background", "card", "popover"];
const surfaces = [...pages, "muted", "secondary", "accent"];

const text: [string, string[]][] = [
  ["foreground", surfaces],
  ["muted-foreground", surfaces],
  ["card-foreground", ["card"]],
  ["popover-foreground", ["popover"]],
  ["primary-foreground", ["primary"]],
  ["secondary-foreground", ["secondary"]],
  ["accent-foreground", ["accent"]],
  // Links, and the texts of messages.
  ["primary", surfaces],
  ["destructive", surfaces],
  ["success", surfaces],
  ["warning", surfaces],
];

// Borders of controls, and the focus ring.
const controls: [string, string[]][] = [
  ["input", surfaces],
  ["ring", surfaces],
];

const pairs = (list: [string, string[]][]) =>
  list.flatMap(([front, behind]) => behind.map((name): [string, string] => [front, name]));

describe.each(["light", "dark"] as const)("%s mode", (mode) => {
  const colours: Colours = tokens.color[mode];
  const rgb = (name: string) =>
    parts(colours[name].replace(/^\{.+\.(.+)\}$/, (_, target: string) => colours[target]));

  it.each(pairs(text))("%s is readable on %s", (front, behind) => {
    expect(contrast(rgb(front), rgb(behind))).toBeGreaterThanOrEqual(4.5);
  });

  it.each(pairs(controls))("%s is visible on %s", (front, behind) => {
    expect(contrast(rgb(front), rgb(behind))).toBeGreaterThanOrEqual(3);
  });

  // shadcn-svelte paints a hovered button in 80% of the main colour. Ours has 75% while pressed.
  it.each(pages)("primary-foreground is readable on a hovered or pressed button on %s", (page) => {
    for (const share of [0.8, 0.75]) {
      const button = mix(rgb("primary"), share, rgb(page));
      expect(contrast(rgb("primary-foreground"), button), `${share}`).toBeGreaterThanOrEqual(4.5);
    }
  });

  // shadcn-svelte paints destructive buttons in a tint of the text's colour. This is the strongest.
  it.each(["destructive", "success", "warning"])("%s is readable on its own tint", (name) => {
    for (const page of pages) {
      const tint = mix(rgb(name), mode === "light" ? 0.2 : 0.3, rgb(page));
      expect(contrast(rgb(name), tint), page).toBeGreaterThanOrEqual(4.5);
    }
  });

  it("no other colour repeats the main colour, except by reference", () => {
    const same = Object.keys(colours).filter(
      (name) => colours[name].toLowerCase() === colours.primary.toLowerCase(),
    );
    expect(same).toEqual(["primary"]);
  });
});
