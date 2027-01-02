import { expect, it } from "vite-plus/test";
import Card from "./card.svelte";
import { classesOf, content, html, text } from "./test-html.ts";

it("puts its content in a box with space inside", () => {
  const markup = html(Card, { children: content("Inside") });
  expect(text(markup)).toEqual(["Inside"]);
  expect(classesOf(markup, "div")).toEqual(
    expect.arrayContaining(["rounded-sm", "border", "bg-card", "p-[min(--spacing(5),6.25vw)]"]),
  );
});

it("leaves the space to its content when that has rows from edge to edge", () => {
  expect(classesOf(html(Card, { children: content("Rows"), flush: true }), "div")).not.toContain(
    "p-[min(--spacing(5),6.25vw)]",
  );
});

it("is not a control", () => {
  expect(html(Card, { children: content("Inside") })).not.toMatch(
    /hover:|focus|active:|tabindex| role=/,
  );
});
