import { expect, it } from "vite-plus/test";
import FieldError from "./field-error.svelte";
import { classesOf, expectHiddenIcons, html, text } from "./test-html.ts";

const show = (...errors: string[]) => html(FieldError, { id: "errors", errors });

it("shows nothing without an error", () => {
  expect(show().trim()).toBe("");
});

it("shows one or several errors, each with an icon, so that colour is not needed", () => {
  expect(text(show("Too short"))).toEqual(["Too short"]);
  expectHiddenIcons(show("Too short"), 1);
  expect(text(show("Too short", "Too common"))).toEqual(["Too short", "Too common"]);
  expectHiddenIcons(show("Too short", "Too common"), 2);
  expect(classesOf(show("Too short"), "div")).toContain("text-destructive");
});

it("has bold, underlined text", () => {
  expect(classesOf(show("Too short"), "div")).toContain("font-bold");
  expect(classesOf(show("Too short"), "span")).toContain("underline");
});

it("has the id for the control that it describes, and breaks long words", () => {
  expect(show("Too short")).toContain('<div id="errors"');
  expect(show("Too short")).toContain("wrap-anywhere");
});
