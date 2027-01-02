import { readFileSync } from "node:fs";
import { expect, it } from "vite-plus/test";

// The plain page that SvelteKit shows when not even the layout can be rendered. It cannot load our
// styles, so its colours are written in it, and this keeps them the same as the design tokens.

const read = (path: string) => readFileSync(new URL(path, import.meta.url), "utf8");
const page = read("./error.html");
const colours: Record<string, string> = JSON.parse(
  read("../../../packages/tokens/tokens.json"),
).color;

it("shows the status and the message that SvelteKit gives it", () => {
  expect(page).toContain("%sveltekit.status%");
  expect(page).toMatch(/<h1[^>]*>%sveltekit\.error\.message%<\/h1>/);
  expect(page).toContain("<title>%sveltekit.error.message%</title>");
});

it("is dark, in the colours of the design tokens", () => {
  expect(page).toMatch(/color-scheme:\s*dark/);
  const used = [...page.matchAll(/#[0-9a-f]{6}\b/gi)].map(([colour]) => colour.toLowerCase());
  expect([...new Set(used)].toSorted()).toEqual(
    [colours.background, colours.foreground, colours.primary].toSorted(),
  );
});

it("loads nothing, because its policy allows only inline styles", () => {
  expect(page).not.toMatch(/<(link|script|img|iframe)\b|\bsrc=|url\(|@import/i);
});
