import { render } from "svelte/server";
import { expect, it } from "vite-plus/test";
import Page from "./+page.svelte";
import { m } from "#lib/paraglide/messages.js";

it("says that the account is deleted and leads to the start page", () => {
  const data = {
    productName: "Test Product",
    supportEmail: "support@example.com",
    appVersion: "1.2.3",
  };
  const { head, body } = render(Page, { props: { data, params: {} } });

  expect(head).toContain("<title>Your account was deleted - Test Product</title>");
  expect(body).toContain(m.account_deleted_title());
  expect(body.indexOf(m.account_deleted_text())).toBeGreaterThan(body.indexOf("</h1>"));
  expect([...body.matchAll(/<a href="([^"]*)"/g)].map(([, href]) => href)).toEqual(["/"]);
  expect(body).toContain(m.error_page_home());
});
