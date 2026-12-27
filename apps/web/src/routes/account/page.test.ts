import { render } from "svelte/server";
import { expect, it } from "vite-plus/test";
import type { PageProps } from "./$types";
import Page from "./+page.svelte";
import { m } from "#lib/paraglide/messages.js";

const data: PageProps["data"] = {
  productName: "Test Product",
  supportEmail: "support@example.com",
  appVersion: "1.2.3",
  account: { displayName: "Max-1", email: "name@example.com" },
};

const show = (form: PageProps["form"]) => render(Page, { props: { data, form, params: {} } });

it("shows the account and a form to log out that works without JavaScript", () => {
  const { head, body } = show(null);

  expect(head).toContain("<title>Your account - Test Product</title>");
  expect(body).toContain("Max-1");
  expect(body).toContain("name@example.com");
  expect(body).toMatch(/<form method="POST"/);
  expect(body).toContain(m.account_log_out());
  expect(body).not.toContain(m.account_log_out_failed());
});

it("says after a try without JavaScript that it failed", () => {
  const message = m.account_log_out_failed();
  const { head, body } = show({ code: "internal_error", message, errors: {}, values: {} });

  expect(head).toContain("<title>Error: Your account - Test Product</title>");
  expect(body).toContain(message);
  expect(body).toContain("Max-1");
});
