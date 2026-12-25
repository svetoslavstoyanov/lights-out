import { createRawSnippet } from "svelte";
import { render } from "svelte/server";
import { expect, it } from "vite-plus/test";
import Layout from "./+layout.svelte";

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
    "The page",
    "Questions or problems?",
    "support@example.com",
    "Licences",
    "Version 1.2.3",
  ]);
  expect(body).toMatch(/href="#content".*<header.*<main id="content" tabindex="-1".*<footer/s);
});

it("lets the browser open the licences, which are no page of the app", () => {
  expect(body).toMatch(
    /<span data-sveltekit-reload[^>]*>\s*<a href="\/licences\/third-party\.txt"/,
  );
});

it("announces nothing at first, outside the content", () => {
  expect(body).toMatch(/<p role="status"[^>]*><\/p>.*<main/s);
});
