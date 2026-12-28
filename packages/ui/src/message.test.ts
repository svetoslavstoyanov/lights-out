import { describe, expect, it } from "vite-plus/test";
import Message from "./message.svelte";
import { classesOf, count, expectHiddenIcons, html, text } from "./test-html.ts";

describe.each([
  ["information", "info", "text-primary"],
  ["success", "circle-check", "text-success"],
  ["warning", "flag", "text-warning"],
  ["error", "triangle-alert", "text-destructive"],
] as const)("%s", (kind, icon, colour) => {
  const markup = html(Message, { kind, title: "Title", text: "Explanation" });

  it("has its own icon and colour", () => {
    expect(markup).toContain(`lucide-${icon} `);
    expect(classesOf(markup, "div")).toEqual(expect.arrayContaining([colour, "border-current"]));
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
  expect(markup).toMatch(/<p class="mt-1">\s*<a[^>]* href="\/confirm-email\/new"/);
});
