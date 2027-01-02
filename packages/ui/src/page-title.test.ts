import { expect, it } from "vite-plus/test";
import PageTitle from "./page-title.svelte";
import { classesOf, html, text } from "./test-html.ts";

it("is the main heading, which can take the focus but is not reached with Tab", () => {
  const markup = html(PageTitle, { title: "The title" });

  expect(markup).toMatch(/<h1 tabindex="-1"[^>]*><span[^>]*>The title<\/span><\/h1>/);
  expect(markup).not.toContain("<p");
});

it("is in capitals by its style only, with a stripe that is drawn behind it", () => {
  const markup = html(PageTitle, { title: "The title" });

  expect(classesOf(markup, "h1")).toEqual(expect.arrayContaining(["uppercase", "italic"]));
  expect(classesOf(markup, "span")).toEqual(
    expect.arrayContaining(["before:-z-10", "before:bg-primary/90"]),
  );
});

// The box of the text runs from the start of its first line to the end of its last word, so the
// stripe at its bottom is under the last line only when the title wraps.
it("draws the stripe from the text and not from the heading, so it follows a wrapped title", () => {
  const markup = html(PageTitle, { title: "The title" });

  expect(classesOf(markup, "h1")).toEqual(
    expect.arrayContaining(["w-fit", "max-w-full", "isolate"]),
  );
  expect(classesOf(markup, "h1")).not.toContain("relative");
  expect(classesOf(markup, "span")).toContain("relative");
});

it("has a text below it", () => {
  const markup = html(PageTitle, { title: "The title", text: "The text" });

  expect(text(markup)).toEqual(["The title", "The text"]);
  expect(classesOf(markup, "p")).toContain("text-muted-foreground");
});
