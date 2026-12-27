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

it("has the skip link, header, content and footer in this order", () => {
  const texts = body
    .split(/<[^>]*>/)
    .map((text) => text.trim())
    .filter(Boolean);
  expect(texts).toEqual([
    "Skip to content",
    "Test Product",
    "Account",
    "The page",
    "Questions or problems?",
    "support@example.com",
    "Terms of use",
    "Privacy policy",
    "Licences",
    "Version 1.2.3",
  ]);
  expect(body).toMatch(/href="#content".*<header.*<main id="content" tabindex="-1".*<footer/s);
});

it("links to the account page from the header, after the product name", () => {
  expect(body).toMatch(/<header[^>]*>.*href="\/".*href="\/account"[^>]*>Account.*<\/header>/s);
});

it("links to the terms and the privacy policy from the footer", () => {
  expect(body).toMatch(/<footer.*href="\/terms".*href="\/privacy"/s);
});

it("lets the browser open the licences, which are no page of the app", () => {
  expect(body).toMatch(
    /<span data-sveltekit-reload[^>]*>\s*<a href="\/licences\/third-party\.txt"/,
  );
});

it("announces nothing at first, outside the content", () => {
  expect(body).toMatch(/<p role="status"[^>]*><\/p>.*<main/s);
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
