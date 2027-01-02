import { readFileSync } from "node:fs";
import { fileURLToPath } from "node:url";
import { expect, it } from "vite-plus/test";

const read = (address: string) => readFileSync(fileURLToPath(import.meta.resolve(address)), "utf8");
const styles = read("./styles.css");
const tokens = read("@lights-out/tokens/tokens.css");

const all = (text: string, pattern: RegExp) => [
  ...new Set([...text.matchAll(pattern)].map((match) => match[1])),
];

it("offers every design token to Tailwind", () => {
  const defined = all(tokens, /^\s*(--[\w-]+):/gm);
  expect(defined).toContain("--primary");
  const unused = defined.filter((name) => !`${styles}${tokens}`.includes(`var(${name})`));
  expect(unused).toEqual([]);
});

it("uses only variables that exist", () => {
  const defined = all(`${tokens}${styles}`, /^\s*(--[\w-]+):/gm);
  const used = all(styles, /var\((--[\w-]+)\)/g);
  expect(used.filter((name) => !defined.includes(name))).toEqual([]);
});

it("loads four faces of the fonts, each for latin and latin-ext, and no others", () => {
  const faces = [
    "barlow/latin-400",
    "barlow/latin-700",
    "barlow-condensed/latin-600",
    "barlow-condensed/latin-800-italic",
  ];
  const expected = faces.flatMap((face) => [face, face.replace("latin", "latin-ext")]);
  expect(all(styles, /@import "@fontsource\/([^"]+)\.css"/g).toSorted()).toEqual(
    expected.toSorted(),
  );
});

it("contains no colours of its own", () => {
  expect(styles).not.toMatch(/#[0-9a-f]{3,8}\b|\b(rgb|hsl|oklch|oklab)a?\(/i);
});
