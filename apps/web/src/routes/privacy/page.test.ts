import { render } from "svelte/server";
import { expect, it } from "vite-plus/test";
import Page from "./+page.svelte";
import { privacySections } from "#lib/legal-sections.ts";
import { m } from "#lib/paraglide/messages.js";

const data = {
  productName: "Test Product",
  productDomain: "example.com",
  supportEmail: "support@example.com",
  appVersion: "1.2.3",
  version: "2000-01-02",
};
const { head, body } = render(Page, { props: { data, params: {} } });
const markup = body.replaceAll(/<!--.*?-->/g, "");

it("has the title in the browser and as the heading", () => {
  expect(head).toContain("<title>Privacy policy - Test Product</title>");
  expect(markup).toMatch(/<h1[^>]*>Privacy policy<\/h1>/);
});

it("says which version this is, and that it is a draft", () => {
  expect(markup).toContain("Version 2000-01-02");
  expect(markup).toContain(m.legal_draft());
});

it("has every section in its order, with the settings in the texts", () => {
  const headings = [...markup.matchAll(/<h2[^>]*>([^<]*)<\/h2>/g)].map((found) => found[1]);

  expect(headings).toEqual(privacySections.map(({ title }) => title(data)));
  for (const value of [data.productName, data.productDomain, data.supportEmail]) {
    expect(markup).toContain(value);
  }
  expect(markup).not.toMatch(/\{|undefined/);
});
