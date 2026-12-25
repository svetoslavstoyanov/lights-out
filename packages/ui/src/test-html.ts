// Helpers for the tests of components.
import { createRawSnippet, type Component } from "svelte";
import { render } from "svelte/server";
import { expect } from "vite-plus/test";

/** The HTML that the server sends, without Svelte's own comments. */
export const html = <Props extends object>(component: Component<Props>, props: NoInfer<Props>) =>
  render(component as Component<any>, { props }).body.replaceAll(/<!--.*?-->/g, "");

/** What a visitor reads, with "|" between elements. */
export const text = (markup: string) =>
  markup
    .replaceAll(/<[^>]*>/g, "|")
    .split("|")
    .map((part) => part.trim())
    .filter(Boolean);

export const count = (markup: string, pattern: RegExp) => [...markup.matchAll(pattern)].length;

/** The classes of the first element with this name. */
export const classesOf = (markup: string, element: string) =>
  markup.match(new RegExp(`<${element}[^>]* class="([^"]*)"`))?.[1].split(" ") ?? [];

/** Children for a component. */
export const content = (label: string) =>
  createRawSnippet(() => ({ render: () => `<b>${label}</b>` }));

/** Every icon stands beside a text that says the same, so screen readers skip it. */
export function expectHiddenIcons(markup: string, icons: number) {
  const found = markup.match(/<svg[^>]*>/g) ?? [];
  expect(found).toHaveLength(icons);
  for (const icon of found) expect(icon).toContain('aria-hidden="true"');
}

/** The keyboard focus is a full ring of 2 px with a gap of 2 px. */
export function expectFocusRing(classes: string[]) {
  expect(classes).toEqual(
    expect.arrayContaining([
      "focus-visible:outline-2",
      "focus-visible:outline-offset-2",
      "focus-visible:outline-ring",
    ]),
  );
}
