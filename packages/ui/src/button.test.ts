import type { ComponentProps } from "svelte";
import { describe, expect, it } from "vite-plus/test";
import Button from "./button.svelte";
import {
  classesOf,
  content,
  count,
  expectFocusRing,
  expectHiddenIcons,
  html,
} from "./test-html.ts";

const show = (props: Partial<ComponentProps<typeof Button>> = {}) =>
  html(Button, { children: content("Save"), onclick: () => {}, ...props } as ComponentProps<
    typeof Button
  >);
const classes = (markup: string) => classesOf(markup, "button");

/** The places for a text inside the button: what is in it, and whether it is seen and read. */
const places = (markup: string) =>
  [...markup.matchAll(/<span([^>]*)>(.*?)<\/span>/gs)].map(([, attributes, inside]) => ({
    text: inside.replaceAll(/<[^>]*>/g, "").trim(),
    seen: !classesOf(`<span${attributes}>`, "span").includes("invisible"),
    read: !attributes.includes('aria-hidden="true"'),
  }));

describe("at rest", () => {
  it("can be pressed and has one text", () => {
    const markup = show();
    expect(markup).toMatch(/<button[^>]* type="button"/);
    expect(markup).not.toMatch(/aria-disabled|\sdisabled/);
    expect(places(markup)).toEqual([{ text: "Save", seen: true, read: true }]);
  });

  it.each([
    [undefined, ["bg-primary", "hover:bg-primary/85", "active:bg-primary/75"]],
    ["main", ["bg-primary", "hover:bg-primary/85", "active:bg-primary/75"]],
    ["second", ["bg-card", "border-input", "hover:bg-muted", "active:bg-secondary"]],
    ["destructive", ["bg-card", "hover:bg-destructive/10", "active:bg-destructive/20"]],
  ] as const)("with the look %s reacts to the pointer", (look, expected) => {
    expect(classes(show({ look }))).toEqual(expect.arrayContaining([...expected]));
  });

  it("is at least 44 px high and shows the keyboard focus", () => {
    expect(classes(show())).toContain("min-h-11");
    expectFocusRing(classes(show()));
  });
});

describe("that deletes", () => {
  const markup = show({ look: "destructive" });

  it("is told apart by a thick border and text of the warning colour, not by a fill", () => {
    expect(classes(markup)).toEqual(
      expect.arrayContaining(["border-2", "border-destructive", "text-destructive", "bg-card"]),
    );
    expect(classes(markup)).not.toContain("bg-primary");
  });

  // Each side of the content takes back the pixel that the thicker border adds.
  it("has the size and shape of the other buttons", () => {
    expect(classes(markup)).toEqual(expect.arrayContaining(["*:-m-px", "min-h-11", "px-4"]));
    expectFocusRing(classes(markup));
  });

  it("is busy like every button", () => {
    const busy = { busy: true, busyLabel: "Saving" };
    expect(show({ look: "destructive", ...busy })).toBe(show(busy));
  });
});

describe("that sends a form", () => {
  it("does so without JavaScript and needs no action", () => {
    expect(show({ type: "submit", onclick: undefined })).toMatch(/<button[^>]* type="submit"/);
  });

  it("looks and says the same while busy", () => {
    const busy = { busy: true, busyLabel: "Saving" };
    expect(show({ type: "submit", ...busy })).toBe(
      show(busy).replace('type="button"', 'type="submit"'),
    );
  });
});

describe("disabled", () => {
  it.each(["main", "second", "destructive"] as const)("the look %s has a dashed border", (look) => {
    const markup = show({ look, disabled: true });
    expect(markup).toMatch(/<button[^>]* disabled/);
    expect(classes(markup)).toEqual(expect.arrayContaining(["border-dashed", "bg-muted"]));
    expect(markup).not.toMatch(/hover:|active:/);
    expect(classes(markup)).not.toEqual(expect.arrayContaining(["border-2"]));
  });

  it("is never busy at the same time", () => {
    const markup = show({ disabled: true, busy: true, busyLabel: "Saving" });
    expect(markup).not.toMatch(/aria-disabled|animate-spin/);
    expect(places(markup)[0]).toEqual({ text: "Save", seen: true, read: true });
  });
});

describe("busy", () => {
  const rest = show({ busy: false, busyLabel: "Saving" });
  const busy = show({ busy: true, busyLabel: "Saving" });

  it("says so without losing the keyboard focus, and does not react to the pointer", () => {
    expect(busy).toMatch(/<button[^>]* aria-disabled="true"/);
    expect(busy).not.toMatch(/\sdisabled|hover:|active:/);
    expect(classes(busy)).toContain("bg-secondary");
    expectFocusRing(classes(busy));
  });

  it("holds both texts, so that the width stays, but only the seen one is its name", () => {
    expect(places(rest)).toEqual([
      { text: "Save", seen: true, read: true },
      { text: "Saving", seen: false, read: false },
    ]);
    expect(places(busy)).toEqual([
      { text: "Save", seen: false, read: false },
      { text: "Saving", seen: true, read: true },
    ]);
  });

  it("turns the icon only while busy, and never with reduced motion", () => {
    expect(rest).not.toContain("animate-spin");
    expect(count(busy, /animate-spin/g)).toBe(1);
    expect(busy).toContain("motion-safe:animate-spin");
    expectHiddenIcons(busy, 1);
  });
});

// Otherwise, a long word with large text pushes the button past a small screen.
it("breaks a word that is too long for its width", () => {
  const markup = html(Button, { children: content("Save") });
  expect(classes(markup)).toEqual(expect.arrayContaining(["min-w-0", "wrap-anywhere"]));
});
