import type { ComponentProps } from "svelte";
import { expect, it } from "vite-plus/test";
import Checkbox from "./checkbox.svelte";
import { classesOf, content, expectFocusRing, expectHiddenIcons, html, text } from "./test-html.ts";

const show = (props: Partial<ComponentProps<typeof Checkbox>> = {}) =>
  html(Checkbox, { name: "accept", children: content("Label"), ...props });
const attribute = (markup: string, element: string, name: string) =>
  markup.match(new RegExp(`<${element}[^>]* ${name}="([^"]*)"`))?.[1];
const box = (markup: string) => classesOf(markup, "input");

it("is a real checkbox with its label", () => {
  const markup = show();
  expect(attribute(markup, "input", "type")).toBe("checkbox");
  expect(attribute(markup, "input", "name")).toBe("accept");
  expect(attribute(markup, "input", "id")).toBeTruthy();
  expect(attribute(markup, "label", "for")).toBe(attribute(markup, "input", "id"));
  expect(text(markup)).toEqual(["Label"]);
  expect(attribute(markup, "input", "aria-describedby")).toBeUndefined();
  expect(attribute(markup, "input", "aria-invalid")).toBe("false");
});

it("can be on from the start", () => {
  expect(show()).not.toMatch(/<input[^>]* checked[ =>]/);
  expect(show({ checked: true })).toMatch(/<input[^>]* checked[ =>]/);
  expect(box(show())).toContain("checked:bg-primary");
  expect(show()).toContain("peer-checked:visible");
  expectHiddenIcons(show(), 1);
});

it("is described by its hint and then its errors, which stand below it", () => {
  const markup = show({ hint: "Hint", errors: ["Please accept this."] });
  const id = attribute(markup, "input", "id");
  expect(attribute(markup, "input", "aria-describedby")).toBe(`${id}-hint ${id}-errors`);
  expect(markup).toMatch(new RegExp(`<p id="${id}-hint"[^>]*>Hint<`));
  expect(markup).toContain(`<div id="${id}-errors"`);
  expect(text(markup)).toEqual(["Label", "Hint", "Please accept this."]);
  expect(attribute(markup, "input", "aria-invalid")).toBe("true");
  expect(box(markup)).toEqual(expect.arrayContaining(["border-2", "border-destructive"]));
});

it("says when it is required", () => {
  expect(show({ required: true })).toMatch(/<input[^>]* required/);
  expect(show()).not.toContain("required");
});

it("stays in the form and keeps its focus while the form is sent", () => {
  const markup = show({ busy: true, checked: true });
  expect(attribute(markup, "input", "aria-disabled")).toBe("true");
  expect(markup).not.toMatch(/\sdisabled/);
  expect(box(markup)).toEqual(expect.arrayContaining(["border-dashed", "bg-field-disabled"]));
  expect(box(markup)).not.toContain("checked:bg-primary");
  expect(show()).not.toContain("aria-disabled");
});

it("shows the keyboard focus, and its label can be hit in a height of 44 px", () => {
  expectFocusRing(box(show()));
  expect(classesOf(show(), "label")).toEqual(expect.arrayContaining(["py-2.5", "-my-2.5"]));
});

it("has a check that inherits its colour, so that it stays visible in the visitor's own colours", () => {
  expect(classesOf(show(), "span")).toContain("text-primary-foreground");
  expect(classesOf(show({ busy: true }), "span")).toContain("text-muted-foreground");
  expect(classesOf(show(), "svg").filter((name) => name.startsWith("text-"))).toEqual([]);
});
