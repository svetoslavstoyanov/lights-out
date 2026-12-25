import { expect, it } from "vite-plus/test";
import Mark from "./mark.svelte";
import { count, expectHiddenIcons, html } from "./test-html.ts";

it("is decoration in the colours of the design, with three lights on and one out", () => {
  const mark = html(Mark, {});

  expectHiddenIcons(mark, 1);
  expect(mark).toMatch(/<rect[^>]* class="fill-primary"/);
  expect(count(mark, /<circle/g)).toBe(4);
  expect(count(mark, /class="fill-none stroke-primary-foreground"/g)).toBe(1);
});
