import { render } from "svelte/server";
import { expect, it } from "vite-plus/test";
import Page from "./+page.svelte";
import { m } from "#lib/paraglide/messages.js";

const data = {
  productName: "Test Product",
  supportEmail: "support@example.com",
  appVersion: "1.2.3",
};
const { head, body } = render(Page, { props: { data, params: {} } });

it("says that an email is on its way, and that the password is needed again", () => {
  expect(head).toContain("<title>Check your email - Test Product</title>");
  expect(body).toContain(m.sign_up_sent_text());
  expect(body).toContain(m.sign_up_sent_password());
});

it("says what to try without an email, with the page that helps", () => {
  const items = body
    .replaceAll(/<!--.*?-->/g, "")
    .split("<li>")
    .slice(1);

  expect(items).toHaveLength(4);
  expect(items[0]).toContain(m.no_email_spam());
  expect(items[1]).toContain(m.no_email_wrong_address());
  expect(items[1]).toContain('href="/sign-up"');
  expect(items[2]).toContain(m.no_email_ask_new());
  expect(items[2]).toContain('href="/confirm-email/new"');
  expect(items[3]).toContain(m.no_email_limit());
});
