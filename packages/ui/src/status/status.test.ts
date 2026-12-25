import { describe, expect, it } from "vite-plus/test";
import { count, expectHiddenIcons, html, text } from "#lib/test-html.ts";
import { StateIndicator, StatusDetails, StatusParts } from "./index.ts";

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
