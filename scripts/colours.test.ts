import { readFileSync } from "node:fs";
import { join } from "node:path";
import { expect, it } from "vite-plus/test";
import { findColours } from "./colours.ts";

/** The colours in a component, without their lines. */
const inSvelte = (code: string) => findColours("test.svelte", code).map(({ colour }) => colour);
const inTypeScript = (code: string) => findColours("looks.ts", code).map(({ colour }) => colour);

it("finds the default colours of Tailwind, also with variants, opacity and sides", () => {
  expect(
    inSvelte(`<p class="text-white hover:bg-red-500/50 dark:border-t-slate-200 p-4 -mt-2">a</p>
<p class={["ring-black!", open && "from-mauve-50"]} class:fill-lime-400={open}>b</p>
<p class="bg-(--color-red-500) sm:text-shadow-sky-300">c</p>`),
  ).toEqual([
    "text-white",
    "bg-red-500",
    "border-t-slate-200",
    "ring-black",
    "from-mauve-50",
    "fill-lime-400",
    "--color-red-500",
    "text-shadow-sky-300",
  ]);
});

it("knows every default colour of the installed Tailwind", () => {
  const theme = join(import.meta.dirname, "../packages/ui/node_modules/tailwindcss/theme.css");
  const classes = [...readFileSync(theme, "utf8").matchAll(/^\s*--color-([\w-]+):/gm)].map(
    ([, name]) => `bg-${name}`,
  );

  expect(classes).toContain("bg-red-500");
  expect(inTypeScript(`const all = "${classes.join(" ")}";`)).toEqual(classes);
});

it("finds arbitrary values in classes", () => {
  expect(
    inSvelte(
      `<p class="bg-[#fff] text-[rgb(1,2,3)] [color:red] shadow-[0_0_4px_oklch(50%_0.1_20)] fill-[rebeccapurple]">a</p>`,
    ),
  ).toEqual(["#fff", "rgb(1,2,3)", "red", "oklch(50%_0.1_20)", "rebeccapurple"]);
});

it("finds colours in styles", () => {
  expect(
    inSvelte(`<p style="top: 0; color: Red" style:border-color="tan" style:--line="#12345678">a</p>
<p style="color: {bad ? 'crimson' : 'inherit'}">b</p>
<style>
  p {
    background: linear-gradient(hsl(1 2% 3%), lab(50% 1 2));
    @apply bg-blue-500;
    border: 1px solid navy;
  }
</style>`),
  ).toEqual([
    "Red",
    "tan",
    "#12345678",
    "crimson",
    "hsl(1 2% 3%)",
    "lab(50% 1 2)",
    "bg-blue-500",
    "navy",
  ]);
});

it("finds colours of drawings and in the script", () => {
  expect(
    inSvelte(`<script lang="ts">
  const looks = { bad: "text-red-700", line: "#1f3fb4" };
  const mixed = \`rgba(\${bad}, 1)\`;
</script>
<svg fill="red" stroke={bad ? "#abc" : "none"}><stop stop-color="gold" /></svg>`),
  ).toEqual(["text-red-700", "#1f3fb4", "rgba(", "red", "#abc", "gold"]);
});

it("finds colours in the class lists of TypeScript files", () => {
  expect(
    inTypeScript(`/** Not bg-red-500. */\nexport const look = ["p-4", "bg-red-500"];`),
  ).toEqual(["bg-red-500"]);
});

it("names the line", () => {
  expect(findColours("test.svelte", `<p\n  class="p-4\n    text-white">a</p>`)).toEqual([
    { file: "test.svelte", line: 3, colour: "text-white" },
  ]);
  expect(findColours("looks.ts", `const a = 1;\nconst b = "bg-white";`)[0]?.line).toBe(2);
});

it("allows design tokens and the values that take over a colour", () => {
  expect(
    inSvelte(`<p class="bg-primary/85 text-card-foreground border-current bg-transparent fill-inherit">a</p>
<p class="bg-(--primary) text-[var(--muted)] [&_svg]:size-5 bg-[color-mix(in_oklab,var(--card)_80%,transparent)]">b</p>
<svg fill="currentColor" stroke="none"><path fill="url(#fade)" /></svg>
<style>
  p { color: inherit; background: transparent; border-color: var(--border); fill: oklch(from var(--ring) l c h / 50%); }
</style>`),
  ).toEqual([]);
});

it("finds no words in text, names, addresses and comments", () => {
  expect(
    inSvelte(`<script lang="ts">
  // The red flag is #fff, like bg-red-500.
  type Flag = "red" | "black";
  const flag: Flag = "red";
  const text = "A red flag, black-and-white";
</script>
<!-- text-white -->
<p class="red-flag" title="A red flag">A red flag #123, rgb(1, 2, 3) and text-white</p>
<a href="#add" id="fade" aria-label="Order #123">Orange</a>
<style>
  .red { font-family: "Black", Tan; animation: gold 1s; grid-area: red; background: url("red.png"); }
</style>`),
  ).toEqual([]);
});
