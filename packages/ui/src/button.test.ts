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
    [undefined, ["before:bg-primary", "hover:before:bg-primary/90", "active:before:bg-primary/85"]],
    ["main", ["before:bg-primary", "hover:before:bg-primary/90", "active:before:bg-primary/85"]],
    [
      "second",
      ["before:border-input-strong", "hover:before:bg-muted", "active:before:bg-secondary"],
    ],
    [
      "destructive",
      [
        "before:bg-destructive",
        "hover:before:bg-destructive/90",
        "active:before:bg-destructive/85",
      ],
    ],
  ] as const)("with the look %s reacts to the pointer", (look, expected) => {
    expect(classes(show({ look }))).toEqual(expect.arrayContaining([...expected]));
  });

  it("is at least 44 px high and shows the keyboard focus", () => {
    expect(classes(show())).toContain("min-h-14");
    expectFocusRing(classes(show()));
  });

  // The button itself stays a rectangle, so that the focus ring is one and nothing is clipped.
  it("is slanted by a shape behind its text, whose border shows in forced colours", () => {
    expect(classes(show())).toEqual(
      expect.arrayContaining(["before:-skew-x-16", "before:border", "before:border-transparent"]),
    );
    expect(classes(show())).not.toContain("-skew-x-16");
  });

  // With two border colours on one shape, the stylesheet's order decides, and the border vanishes.
  it.each([{ look: "second" }, { look: "second", disabled: true }] as const)(
    "hides no border that should be seen: %o",
    (props) => {
      expect(classes(show(props))).not.toContain("before:border-transparent");
    },
  );

  // The slant grows with the height, which large text makes several lines.
  it("keeps the slant of a tall button from widening the page", () => {
    expect(classes(show())).toContain("overflow-x-clip");
  });
});

describe("that deletes", () => {
  const markup = show({ look: "destructive" });

  // The thicker border is seen only when the visitor's own colours replace the fill.
  it("is filled in the colour of errors, with a thicker border for forced colours", () => {
    expect(classes(markup)).toEqual(
      expect.arrayContaining([
        "before:border-2",
        "before:border-transparent",
        "before:bg-destructive",
        "text-primary-foreground",
      ]),
    );
    expect(classes(markup)).not.toContain("before:bg-primary");
  });

  // The border belongs to the shape behind the text, so it adds nothing to the size.
  it("has the size and shape of the other buttons", () => {
    expect(classes(markup)).toEqual(
      expect.arrayContaining(["min-h-14", "px-5", "sm:px-6", "before:-skew-x-16"]),
    );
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
    expect(classes(markup)).toEqual(
      expect.arrayContaining([
        "before:border-dashed",
        "before:border-input-strong",
        "before:bg-muted",
        "text-muted-foreground",
      ]),
    );
    expect(markup).not.toMatch(/hover:|active:/);
    expect(classes(markup)).not.toContain("before:border-2");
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
    expect(classes(busy)).toContain("before:bg-secondary");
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
