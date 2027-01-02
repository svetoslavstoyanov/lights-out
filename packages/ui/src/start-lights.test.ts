import { describe, expect, it } from "vite-plus/test";
import StartLights from "./start-lights.svelte";
import { count, html } from "./test-html.ts";

describe.each([undefined, "small", "large"] as const)("in the size %s", (size) => {
  const markup = html(StartLights, { size });

  it("is decoration that screen readers skip, with five columns of two lamps", () => {
    expect(markup).toMatch(/^<span aria-hidden="true"/);
    expect(count(markup, /bg-start-light/g)).toBe(10);
    expect(count(markup, /bg-background/g)).toBe(5);
    expect(markup).not.toContain("animate-");
  });

  // The visitor's own colours replace the backgrounds, but then show a transparent border.
  it("keeps a border around each shape, for forced colours", () => {
    expect(count(markup, /border border-transparent/g)).toBe(15);
  });
});
