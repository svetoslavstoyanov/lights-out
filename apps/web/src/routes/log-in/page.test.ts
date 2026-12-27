import { render } from "svelte/server";
import { expect, it } from "vite-plus/test";
import Page from "./+page.svelte";
import { m } from "#lib/paraglide/messages.js";

function show(confirmed: boolean) {
  const data = {
    productName: "Test Product",
    supportEmail: "support@example.com",
    appVersion: "1.2.3",
    confirmed,
    needed: false,
  };
  return render(Page, { props: { data, form: null, params: {} } });
}

it("says after confirming that the visitor can now log in", () => {
  const { head, body } = show(true);

  expect(head).toContain("<title>Log in - Test Product</title>");
  expect(body).toContain(m.log_in_confirmed());
  expect(body).toContain("lucide-circle-check ");
});

it("says nothing about confirming when the visitor just opens the page", () => {
  const { head, body } = show(false);

  expect(head).toContain("<title>Log in - Test Product</title>");
  expect(body).toContain(m.log_in_title());
  expect(body).not.toContain(m.log_in_confirmed());
});
