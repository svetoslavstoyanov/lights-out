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

// The sentences of plan.md and of 003, which say what the app really stores.
it.each([
  "When you delete your account, we remove it at once.",
  "An email that still waits to be sent can keep your address in the memory of our server until it is sent or given up, usually within a minute.",
  "Backups may hold your data for up to 30 days after the deletion.",
  "Only opening or using a page that needs a login, such as your account page, counts as using the session. Public pages do not count.",
  "After the right password, we delete the note. If your email address is not confirmed yet, a login with the right password counts like a wrong one, so the note stays. We delete all notes that are left within about two hours.",
  "Some of these emails have a link that works only once. We store only a hash of the link, with when we made it, when it stops working, and when it was used or replaced by a newer one. We delete this about 7 days after the link stops working, or earlier together with the account.",
])("says: %s", (sentence) => {
  expect(markup).toContain(sentence);
});
