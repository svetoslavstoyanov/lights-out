import { expect, it } from "vite-plus/test";
import HintList from "./hint-list.svelte";
import { count, html, text } from "./test-html.ts";

const items = [
  { text: "First hint" },
  { text: "Second hint", link: { href: "/there", text: "Go there" } },
];
const markup = html(HintList, { title: "Nothing there?", items });

it("has a heading above a list with one item for each hint", () => {
  expect(markup).toMatch(/<h2[^>]*>Nothing there\?<\/h2>\s*<ul/);
  expect(count(markup, /<li[ >]/g)).toBe(2);
  expect(text(markup)).toEqual(["Nothing there?", "First hint", "Second hint", "Go there"]);
});

it("puts the link of a hint on a line of its own, inside its item", () => {
  expect(markup).toMatch(/Second hint<\/p>\s*<p class="mt-1">\s*<a href="\/there"/);
  expect(count(markup, /<a /g)).toBe(1);
});

it("keeps its bullets, so that screen readers say that it is a list", () => {
  expect(markup).toMatch(/<ul class="[^"]*list-disc[^"]*marker:text-primary/);
});

it("breaks a word that is too long for a small screen with large text", () => {
  expect(markup).toContain("wrap-anywhere");
});
