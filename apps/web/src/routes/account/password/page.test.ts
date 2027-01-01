import { render } from "svelte/server";
import { expect, it } from "vite-plus/test";
import type { PageProps } from "./$types";
import Page from "./+page.svelte";
import { m } from "#lib/paraglide/messages.js";
function show(form: PageProps["form"] = null, email: string | undefined = "name@example.com") {
  const data = {
    productName: "Test Product",
    supportEmail: "support@example.com",
    appVersion: "1.2.3",
    email,
  };
  const { head, body } = render(Page, { props: { data, form, params: {} } });
  return {
    title: /<title>(.*)<\/title>/.exec(head)?.[1],
    // Without the comments that Svelte puts between its parts.
    body: body.replaceAll(/<!--.*?-->/g, ""),
  };
}

const failed = (
  code: string,
  message: string,
  errors: Record<string, string[]> = {},
): PageProps["form"] => ({ code, message, errors, values: {} });

/** The addresses that the page leads to. */
const links = (body: string) => [...body.matchAll(/<a href="([^"]*)"/g)].map(([, href]) => href);
const names = (body: string) => [...body.matchAll(/<input[^>]* name="(\w+)"/g)].map(([, n]) => n);
/** The opening tag of the input with this name. */
const input = (body: string, name: string) =>
  new RegExp(`<input[^>]*name="${name}"[^>]*>`).exec(body)![0];
const fields = ["currentPassword", "newPassword"];

it("tells a password manager the address of the account, without showing or sending it", () => {
  const { body } = show();

  // The first input of the form.
  const [first] = /<input[^>]*>/.exec(body)!;
  for (const part of ['type="email"', 'autocomplete="username"', 'value="name@example.com"']) {
    expect(first).toContain(part);
  }
  expect(first).toMatch(/ hidden/);
  expect(first).toMatch(/ readonly/);
  expect(first).not.toMatch(/ name=/);
});

it("keeps the form and its message when the address could not be loaded", () => {
  const message = m.change_password_failed();
  const data = { productName: "Test Product", supportEmail: "", appVersion: "", email: undefined };
  const form = failed("internal_error", message);
  const { body } = render(Page, { props: { data, form, params: {} } });

  expect(body).not.toContain('type="email"');
  expect(body).toContain(message);
  expect(names(body)).toEqual(fields);
});

it.each([
  ["currentPassword", "wrong", m.change_password_wrong_password()],
  ["newPassword", "too common", m.error_field_too_common()],
])("shows at %s and above the form that it is %s", (field, _, error) => {
  const message = m.error_validation_failed();
  const { title, body } = show(failed("validation_failed", message, { [field]: [error] }));

  expect(title).toBe("Error: Change your password - Test Product");
  expect(body.indexOf(message)).toBeGreaterThan(-1);
  expect(body.indexOf(message)).toBeLessThan(body.indexOf(m.form_all_required()));
  expect(body).toContain(error);
  for (const name of fields) {
    expect(input(body, name)).toContain(`aria-invalid="${name === field}"`);
    expect(input(body, name)).not.toMatch(/value="[^"]/);
  }
  expect(links(body)).toEqual(["/account"]);
});

it("offers a new password in the message of a lock", () => {
  const { title, body } = show(failed("login_locked", m.error_login_locked()));

  expect(title).toBe("Error: Change your password - Test Product");
  expect(body).toContain(m.error_login_locked());
  expect(body).toContain(m.forgot_password_title());
  expect(links(body)).toEqual(["/forgot-password", "/account"]);
});

it.each([
  ["over the limit", "too_many_requests", m.error_too_many_requests()],
  ["failed", "internal_error", m.change_password_failed()],
])("says above the form why a try did not work: %s", (_, code, message) => {
  const { title, body } = show(failed(code, message));

  expect(title).toBe("Error: Change your password - Test Product");
  expect(body).toContain("lucide-triangle-alert ");
  expect(body.indexOf(message)).toBeGreaterThan(-1);
  expect(body.indexOf(message)).toBeLessThan(body.indexOf(m.form_all_required()));
  expect(links(body)).toEqual(["/account"]);
});
