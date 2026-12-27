import { render } from "svelte/server";
import { expect, it } from "vite-plus/test";
import type { PageProps } from "./$types";
import Page from "./+page.svelte";
import { m } from "#lib/paraglide/messages.js";

const data = {
  productName: "Test Product",
  supportEmail: "support@example.com",
  appVersion: "1.2.3",
};
const values = { email: "name@example.com" };

/** The page as the server sends it, which is all that a visitor without JavaScript has. */
function show(form: PageProps["form"]) {
  const { head, body } = render(Page, { props: { data, form, params: {} } });
  const input = /<input[^>]* name="email"[^>]*>/.exec(body)![0];
  return { title: /<title>(.*)<\/title>/.exec(head)?.[1], body, input };
}

it("asks for the address, and sends it without JavaScript", () => {
  const { title, body } = show(null);

  expect(title).toBe("Reset your password - Test Product");
  expect(body).toMatch(/<form method="POST" novalidate/);
  expect(body).not.toContain(m.forgot_password_sent());
});

it("says after sending what happens next, and keeps the form with the address", () => {
  const { title, body, input } = show({ sent: true, values });

  expect(title).toBe("Check your email - Test Product");
  expect(body).toContain(m.forgot_password_title());
  expect(body).toContain(m.forgot_password_sent());
  expect(input).toContain('value="name@example.com"');
  expect(input).toContain('aria-invalid="false"');
});

it("shows why a try failed", () => {
  const { title, body, input } = show({
    code: "validation_failed",
    message: "Please check",
    errors: { email: ["Wrong address"] },
    values,
  });

  expect(title).toBe("Error: Reset your password - Test Product");
  expect(body).toContain("Please check");
  expect(body).toContain("Wrong address");
  expect(input).toContain('value="name@example.com"');
  expect(input).toContain('aria-invalid="true"');
  expect(body).not.toContain(m.forgot_password_sent());
});
