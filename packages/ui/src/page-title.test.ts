import { expect, it } from "vite-plus/test";
import PageTitle from "./page-title.svelte";
import { classesOf, html, text } from "./test-html.ts";

it("is the main heading, which can take the focus but is not reached with Tab", () => {
  const markup = html(PageTitle, { title: "The title" });

  expect(markup).toMatch(/<h1 tabindex="-1"[^>]*>The title<\/h1>/);
  expect(markup).not.toContain("<p");
});

it("has a text below it", () => {
  const markup = html(PageTitle, { title: "The title", text: "The text" });

  expect(text(markup)).toEqual(["The title", "The text"]);
  expect(classesOf(markup, "p")).toContain("text-muted-foreground");
});
