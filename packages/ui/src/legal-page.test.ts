import { describe, expect, it } from "vite-plus/test";
import LegalPage from "./legal-page.svelte";
import { classesOf, count, expectHiddenIcons, html, text } from "./test-html.ts";

const props = {
  title: "Rules",
  version: "Version 1",
  notice: "A draft.",
  sections: [
    { title: "First", text: "One.\n\nTwo." },
    { title: "Second", text: "Three." },
  ],
};
const markup = html(LegalPage, props);

it("has the title, the version, the notice and the sections in this order", () => {
  expect(text(markup)).toEqual([
    "Rules",
    "Version 1",
    "A draft.",
    "First",
    "One.",
    "Two.",
    "Second",
    "Three.",
  ]);
});

it("has one h1 and an h2 for every section", () => {
  expect(count(markup, /<h1[ >]/g)).toBe(1);
  expect(count(markup, /<h2[ >]/g)).toBe(2);
  expect(markup).not.toMatch(/<h[3-6]/);
});

it("starts a paragraph at every blank line", () => {
  expect(markup).toMatch(/<p[^>]*>One\.<\/p>\s*<p[^>]*>Two\.<\/p>/);
});

it("shows the notice as information, with an icon that is not read", () => {
  expectHiddenIcons(markup, 1);
  expect(markup).toContain('data-kind="information"');
});

it("breaks a long word, such as an address, instead of pushing past the screen", () => {
  expect(classesOf(markup, "div")).toContain("wrap-anywhere");
});

describe("without sections", () => {
  const empty = html(LegalPage, { ...props, sections: [] });

  it("still has the title, the version and the notice", () => {
    expect(text(empty)).toEqual(["Rules", "Version 1", "A draft."]);
  });
});
