import type { Component, ComponentProps } from "svelte";
import { render } from "svelte/server";
import { describe, expect, it } from "vite-plus/test";
import {
  RefreshButton,
  StateIndicator,
  StatusDetails,
  StatusMessage,
  StatusParts,
} from "./index.ts";

/** The HTML that the server sends, without Svelte's own comments. */
const html = <Props extends object>(component: Component<Props>, props: NoInfer<Props>) =>
  render(component as Component<any>, { props }).body.replaceAll(/<!--.*?-->/g, "");

/** What a visitor reads, with "|" between elements. */
const text = (markup: string) =>
  markup
    .replaceAll(/<[^>]*>/g, "|")
    .split("|")
    .map((part) => part.trim())
    .filter(Boolean);

const count = (markup: string, pattern: RegExp) => [...markup.matchAll(pattern)].length;

/** Every icon stands beside a text that says the same, so screen readers skip it. */
function expectHiddenIcons(markup: string, icons: number) {
  const found = markup.match(/<svg[^>]*>/g) ?? [];
  expect(found).toHaveLength(icons);
  for (const icon of found) expect(icon).toContain('aria-hidden="true"');
}

describe("StateIndicator", () => {
  it.each([
    ["working", "circle-check", "text-success"],
    ["unavailable", "circle-x", "text-destructive"],
    ["unknown", "circle-question-mark", "text-muted-foreground"],
  ] as const)("shows %s with a text, an icon and a colour", (state, icon, colour) => {
    const markup = html(StateIndicator, { state, label: "Label of the state" });

    expect(text(markup)).toEqual(["Label of the state"]);
    expect(markup).toContain(`lucide-${icon}`);
    expect(markup).toContain(colour);
    expectHiddenIcons(markup, 1);
  });
});

describe("StatusParts", () => {
  const markup = html(StatusParts, {
    title: "Title",
    parts: [
      { name: "First", state: "working", stateLabel: "Good" },
      { name: "Second", state: "unknown", stateLabel: "Not known" },
    ],
  });

  it("is a region named by its heading", () => {
    const id = markup.match(/<section[^>]* aria-labelledby="([^"]+)"/)?.[1];
    expect(id).toBeTruthy();
    expect(markup).toMatch(new RegExp(`<h2[^>]* id="${id}"[^>]*>Title</h2>`));
  });

  it("lists each part directly followed by its state", () => {
    expect(text(markup)).toEqual(["Title", "First", "Good", "Second", "Not known"]);
    expect(count(markup, /<dl/g)).toBe(1);
    expect(count(markup, /<\/dt>\s*<dd/g)).toBe(2);
  });
});

describe("StatusMessage", () => {
  const markup = html(StatusMessage, { title: "Title", text: "Explanation" });

  it("shows its title and text as paragraphs, with a hidden icon", () => {
    expect(text(markup)).toEqual(["Title", "Explanation"]);
    expect(count(markup, /<p[ >]/g)).toBe(2);
    expect(markup).not.toMatch(/<h\d/);
    expectHiddenIcons(markup, 1);
  });

  it("does not announce itself, because the page has one element for that", () => {
    expect(markup).not.toMatch(/ role=| aria-live=/);
  });
});

describe("StatusDetails", () => {
  const version = { label: "Version label", value: "1.2.3" };

  it("shows the version and the time of the last check, in the font for numbers", () => {
    const markup = html(StatusDetails, {
      version,
      lastChecked: { label: "Time label", value: "Some time", dateTime: "2026-12-24T14:32:05Z" },
    });

    expect(text(markup)).toEqual(["Version label", "1.2.3", "Time label", "Some time"]);
    expect(markup).toContain('<time datetime="2026-12-24T14:32:05Z">Some time</time>');
    expect(count(markup, /<\/dt>\s*<dd[^>]*font-number/g)).toBe(2);
  });

  it("leaves out the last check when no report arrived", () => {
    const markup = html(StatusDetails, { version });

    expect(text(markup)).toEqual(["Version label", "1.2.3"]);
    expect(markup).not.toContain("<time");
    expect(count(markup, /<dt/g)).toBe(1);
  });
});

/** The label of the button that can be seen. The other one keeps its place, so that the width stays. */
const seen = (markup: string) =>
  [...markup.matchAll(/<span class="([^"]*)">(.*?)<\/span>/gs)]
    .filter(([, classes]) => !classes.split(" ").includes("invisible"))
    .flatMap(([, , content]) => text(content));

describe("RefreshButton", () => {
  const props: Omit<ComponentProps<typeof RefreshButton>, "busy"> = {
    label: "Refresh",
    busyLabel: "Busy",
    onrefresh: () => {},
  };
  const rest = html(RefreshButton, { ...props, busy: false });
  const busy = html(RefreshButton, { ...props, busy: true });

  it("can be pressed at rest", () => {
    expect(rest).toMatch(/<button[^>]* type="button"/);
    expect(rest).not.toMatch(/aria-disabled|\sdisabled/);
    expect(seen(rest)).toEqual(["Refresh"]);
  });

  it("says that it is busy without losing the keyboard focus", () => {
    expect(busy).toMatch(/<button[^>]* aria-disabled="true"/);
    expect(busy).not.toMatch(/\sdisabled/);
    expect(seen(busy)).toEqual(["Busy"]);
  });

  it("always holds both labels, so its width does not change", () => {
    expect(text(rest)).toEqual(["Refresh", "Busy"]);
    expect(text(busy)).toEqual(["Refresh", "Busy"]);
    expectHiddenIcons(rest, 2);
  });

  it("turns the icon only while busy, and never with reduced motion", () => {
    expect(rest).not.toContain("animate-spin");
    expect(count(busy, /animate-spin/g)).toBe(1);
    expect(busy).toContain("motion-safe:animate-spin");
  });

  it("shows the keyboard focus as a full ring with a gap", () => {
    for (const name of ["outline-2", "outline-offset-2", "outline-ring"]) {
      expect(rest).toContain(`focus-visible:${name}`);
    }
  });
});
