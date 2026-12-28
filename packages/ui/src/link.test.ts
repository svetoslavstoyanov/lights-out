import { describe, expect, it } from "vite-plus/test";
import Link from "./link.svelte";
import { classesOf, content, expectFocusRing, html, text } from "./test-html.ts";

type Look = "text" | "inline" | "quiet" | "main" | "second";
const show = (look?: Look) => html(Link, { href: "/somewhere", children: content("Go"), look });
const classes = (look?: Look) => classesOf(show(look), "a");

describe.each([undefined, "text", "inline", "quiet", "main", "second"] as const)(
  "the look %s",
  (look) => {
    it("is a link and not a button", () => {
      expect(show(look)).toMatch(/^<a[^>]* href="\/somewhere"/);
      expect(show(look)).not.toMatch(/<button| role=/);
      expect(text(show(look))).toEqual(["Go"]);
    });

    it("shows the keyboard focus", () => expectFocusRing(classes(look)));
  },
);

it("in a text is always underlined, and more so on hover and while pressed", () => {
  expect(classes()).toEqual(
    expect.arrayContaining([
      "text-primary",
      "underline",
      "decoration-1",
      "hover:decoration-2",
      "active:decoration-2",
      "active:text-foreground",
    ]),
  );
});

it("inside a sentence looks the same, but wraps with the words around it", () => {
  expect(classes("inline")).toEqual(expect.arrayContaining(["text-primary", "underline"]));
  expect(show("inline")).not.toMatch(/inline-block|inline-flex/);
});

it("that is quiet is underlined only on hover and while pressed", () => {
  expect(classes("quiet")).not.toContain("underline");
  expect(classes("quiet")).toEqual(
    expect.arrayContaining(["hover:underline", "active:underline", "hover:decoration-2"]),
  );
});

it.each([
  ["text", "leading-6"],
  ["quiet", "min-h-6"],
  ["main", "min-h-11"],
  ["second", "min-h-11"],
] as const)("with the look %s is high enough to hit", (look, height) => {
  expect(classes(look)).toContain(height);
});

it.each([
  ["main", "bg-primary"],
  ["second", "bg-card"],
] as const)("with the look %s has the colour of that button", (look, colour) => {
  expect(classes(look)).toContain(colour);
});

it.each([undefined, "main"] as const)("with the look %s can open a new tab", (look) => {
  const props = { href: "/somewhere", children: content("Go"), look };
  expect(html(Link, props)).not.toContain("target");
  expect(html(Link, { ...props, newTab: true })).toMatch(/^<a[^>]* target="_blank"/);
});

it.each(["main", "second"] as const)("with the look %s breaks a word that is too long", (look) => {
  expect(classes(look)).toEqual(expect.arrayContaining(["min-w-0", "wrap-anywhere"]));
});
