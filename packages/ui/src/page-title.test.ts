import { expect, it } from "vite-plus/test";
import PageTitle from "./page-title.svelte";
import { classesOf, html, text } from "./test-html.ts";

it("is the main heading, which can take the focus but is not reached with Tab", () => {
  const markup = html(PageTitle, { title: "The title" });

  expect(markup).toMatch(/<h1 tabindex="-1"[^>]*>The title<\/h1>/);
  expect(markup).not.toContain("<p");
});

it("is in capitals by its style only, with a stripe that is drawn behind it", () => {
  const markup = html(PageTitle, { title: "The title" });

  expect(classesOf(markup, "h1")).toEqual(
    expect.arrayContaining(["uppercase", "italic", "before:-z-10", "before:bg-primary/90"]),
  );
});

// The stripe is as wide as the title, also when that wraps to several lines.
it("wraps a long title, and the stripe stays within the space of the heading", () => {
  const classes = classesOf(html(PageTitle, { title: "The title" }), "h1");

  expect(classes).toEqual(expect.arrayContaining(["w-fit", "max-w-full", "relative"]));
});

it("has a text below it", () => {
  const markup = html(PageTitle, { title: "The title", text: "The text" });

  expect(text(markup)).toEqual(["The title", "The text"]);
  expect(classesOf(markup, "p")).toContain("text-muted-foreground");
});
