import { createRawSnippet } from "svelte";
import { render } from "svelte/server";
import { expect, it, vi } from "vite-plus/test";
import Layout from "./+layout.svelte";
import { live } from "#lib/refresh.svelte.ts";

/** What the layout asks to be called during a navigation. */
const hooks = vi.hoisted(() => ({
  onNavigate: (_navigation: object) => {},
  afterNavigate: (_navigation: object) => {},
}));
vi.mock("$app/navigation", () => ({
  onNavigate: (callback: (navigation: object) => void) => (hooks.onNavigate = callback),
  afterNavigate: (callback: (navigation: object) => void) => (hooks.afterNavigate = callback),
  goto: () => {},
}));

const data = {
  productName: "Test Product",
  supportEmail: "support@example.com",
  appVersion: "1.2.3",
};
const children = createRawSnippet(() => ({ render: () => "<h1>The page</h1>" }));
const body = render(Layout, { props: { data, params: {}, children } }).body.replaceAll(
  /<!--.*?-->/g,
  "",
);

it("lets the browser open the licences, which are no page of the app", () => {
  expect(body).toMatch(
    /<span data-sveltekit-reload[^>]*>\s*<a href="\/licences\/third-party\.txt"/,
  );
});

it("empties the announcement before the page changes, so that a new page can fill it", () => {
  live.announcement = "About the page before";
  hooks.onNavigate({ type: "link" });
  expect(live.announcement).toBe("");

  // A page may say something after the navigation, before or after the layout is told.
  live.announcement = "About this page";
  hooks.afterNavigate({ type: "link" });
  expect(live.announcement).toBe("About this page");
});
