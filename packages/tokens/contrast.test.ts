import { expect, it } from "vite-plus/test";
import tokens from "./tokens.json" with { type: "json" };

type Colours = Record<string, string>;

const parts = (hex: string) => [1, 3, 5].map((at) => parseInt(hex.slice(at, at + 2), 16));

/** `share` of a colour painted over another one, as in the class `bg-primary/80`. */
const mix = (top: number[], share: number, under: number[]) =>
  top.map((part, i) => part * share + under[i] * (1 - share));

/** https://www.w3.org/TR/WCAG22/#dfn-relative-luminance */
function luminance(channels: number[]): number {
  const [r, g, b] = channels.map((part) => {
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
const messages = ["destructive-surface", "success-surface", "warning-surface"];
const surfaces = [...pages, "field", "field-disabled", "muted", "secondary", "accent"];

const text: [string, string[]][] = [
  // Also the links inside an error or a message.
  ["foreground", [...surfaces, ...messages]],
  // Hints, and the texts of disabled controls.
  ["muted-foreground", surfaces],
  ["card-foreground", ["card"]],
  ["popover-foreground", ["popover"]],
  ["primary-foreground", ["primary"]],
  ["secondary-foreground", ["secondary"]],
  ["accent-foreground", ["accent"]],
  ["link", surfaces],
  // Errors on a field or a page, and the words and icons of messages.
  ["destructive", [...surfaces, "destructive-surface"]],
  ["success", [...surfaces, "success-surface"]],
  ["warning", [...surfaces, "warning-surface"]],
];

// Borders of controls, the focus ring, and shapes that tell something apart. `border` and
// `start-light` are decoration only, so nothing is asked of them.
const controls: [string, string[]][] = [
  ["input", [...pages, "field", "field-disabled"]],
  ["input-strong", [...pages, "field", "field-disabled", "muted"]],
  ["ring", [...surfaces, ...messages]],
  ["primary", [...pages, "field"]],
  // The bar at the left of an information message.
  ["muted-foreground", ["card", "background"]],
];

const pairs = (list: [string, string[]][]) =>
  list.flatMap(([front, behind]) => behind.map((name): [string, string] => [front, name]));

const colours: Colours = tokens.color;

function rgb(name: string): number[] {
  const value = colours[name];
  const target = value.match(/^\{color\.(.+)\}$/)?.[1];
  return target ? rgb(target) : parts(value);
}

it.each(pairs(text))("%s is readable on %s", (front, behind) => {
  expect(contrast(rgb(front), rgb(behind))).toBeGreaterThanOrEqual(4.5);
});

it.each(pairs(controls))("%s is visible on %s", (front, behind) => {
  expect(contrast(rgb(front), rgb(behind))).toBeGreaterThanOrEqual(3);
});

// A hovered button has 90% of the main colour, and 85% while pressed (packages/ui/src/looks.ts).
it.each(pages)("primary-foreground is readable on a hovered or pressed button on %s", (page) => {
  for (const share of [0.9, 0.85]) {
    const button = mix(rgb("primary"), share, rgb(page));
    expect(contrast(rgb("primary-foreground"), button), `${share}`).toBeGreaterThanOrEqual(4.5);
  }
});

// The lower part of a page title crosses its stripe, which has 90% of the main colour
// (packages/ui/src/page-title.svelte). A title is large text, which needs 3:1.
it("foreground is readable on the stripe of a page title", () => {
  const stripe = mix(rgb("primary"), 0.9, rgb("background"));
  expect(contrast(rgb("foreground"), stripe)).toBeGreaterThanOrEqual(3);
});

// A button that deletes is filled, and has 90% of its colour when hovered and 85% while pressed.
it.each(pages)("primary-foreground is readable on a button that deletes, on %s", (page) => {
  for (const share of [1, 0.9, 0.85]) {
    const button = mix(rgb("destructive"), share, rgb(page));
    expect(contrast(rgb("primary-foreground"), button), `${share}`).toBeGreaterThanOrEqual(4.5);
  }
});

it("no other colour repeats the main colour, except by reference", () => {
  const same = Object.keys(colours).filter(
    (name) => colours[name].toLowerCase() === colours.primary.toLowerCase(),
  );
  expect(same).toEqual(["primary"]);
});
