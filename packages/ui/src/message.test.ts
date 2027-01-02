import { describe, expect, it } from "vite-plus/test";
import Message from "./message.svelte";
import { classesOf, count, expectHiddenIcons, html, text } from "./test-html.ts";

const paragraphs = (markup: string) =>
  [...markup.matchAll(/<p(?=[ >])[^>]*>/g)].map(([tag]) => classesOf(tag, "p"));

it("has a different icon for each kind", () => {
  const icons = (["information", "success", "warning", "error"] as const).map(
    (kind) => html(Message, { kind, text: "Explanation" }).match(/ d="([^"]+)"/)![1],
  );
  expect(new Set(icons).size).toBe(4);
});

describe.each([
  ["information", "muted-foreground", "bg-card"],
  ["success", "success", "bg-success-surface"],
  ["warning", "warning", "bg-warning-surface"],
  ["error", "destructive", "bg-destructive-surface"],
] as const)("%s", (kind, colour, surface) => {
  const markup = html(Message, { kind, title: "Title", text: "Explanation" });

  it("has a centred icon, a bar at the left and its own surface", () => {
    expect(classesOf(markup, "div")).toEqual(
      expect.arrayContaining(["border-l-4", `border-l-${colour}`, surface]),
    );
    expect(classesOf(markup, "svg")).toContain(`text-${colour}`);
    expectHiddenIcons(markup, 1);
  });

  it("shows its title and text as paragraphs", () => {
    expect(text(markup)).toEqual(["Title", "Explanation"]);
    expect(count(markup, /<p[ >]/g)).toBe(2);
    expect(markup).not.toMatch(/<h\d/);
  });

  it("does not announce itself, because the page has one element for that", () => {
    expect(markup).not.toMatch(/ role=| aria-live=/);
  });
});

const errorLook = ["font-bold", "underline", "text-destructive"];

it("makes the first line of an error bold and underlined, and no other line", () => {
  const [only] = paragraphs(html(Message, { kind: "error", text: "Explanation" }));
  expect(only).toEqual(expect.arrayContaining(errorLook));

  const [title, explanation] = paragraphs(
    html(Message, { kind: "error", title: "Title", text: "Explanation" }),
  );
  expect(title).toEqual(expect.arrayContaining(errorLook));
  expect(explanation).not.toContain("underline");

  const [other] = paragraphs(html(Message, { kind: "warning", text: "Explanation" }));
  expect(other).not.toContain("underline");
});

it("can have no title", () => {
  const markup = html(Message, { kind: "error", text: "Explanation" });
  expect(text(markup)).toEqual(["Explanation"]);
  expect(count(markup, /<p[ >]/g)).toBe(1);
  expect(markup).not.toContain("mt-1");
});

it("breaks a word that is too long for a small screen with large text", () => {
  expect(html(Message, { kind: "error", text: "Explanation" })).toContain("wrap-anywhere");
});

it("can have a link on a line of its own", () => {
  const link = { href: "/confirm-email/new", text: "Ask for a new link" };
  const markup = html(Message, { kind: "error", text: "Explanation", link });
  expect(text(markup)).toEqual(["Explanation", "Ask for a new link"]);
  expect(markup).toMatch(/<p class="mt-2">\s*<a[^>]* href="\/confirm-email\/new"/);
  // The link is told apart from the error's own text by its colour, and from plain text by its line.
  expect(markup).toMatch(/class="[^"]*\[&amp;_a\]:text-foreground \[&amp;_a\]:underline/);
});

// With the visitor's own colours, an icon with a colour of its own would keep it and fade into the
// background. It takes the colour of the text around it instead.
it("keeps its icon visible when the visitor's colours replace ours", () => {
  const markup = html(Message, { kind: "error", text: "Explanation" });
  expect(classesOf(markup, "svg")).toContain("forced-colors:text-current");
});
