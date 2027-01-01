import { render } from "svelte/server";
import { expect, it } from "vite-plus/test";
import type { PageProps } from "./$types";
import Page from "./+page.svelte";
import { m } from "#lib/paraglide/messages.js";
const data: PageProps["data"] = {
  productName: "Test Product",
  supportEmail: "support@example.com",
  appVersion: "1.2.3",
};

/** The page without the comments that Svelte puts between its parts. */
function show(form: PageProps["form"] = null) {
  const { head, body } = render(Page, { props: { data, form, params: {} } });
  return {
    title: /<title>(.*)<\/title>/.exec(head)?.[1],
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
const input = (body: string) => /<input[^>]*name="password"[^>]*>/.exec(body)![0];

it.each([["wrong", m.delete_account_wrong_password()]])(
  "shows at the field and above the form that the password is %s",
  (_, error) => {
    const message = m.error_validation_failed();
    const { title, body } = show(failed("validation_failed", message, { password: [error] }));

    expect(title).toBe("Error: Delete your account - Test Product");
    expect(body.indexOf(message)).toBeGreaterThan(-1);
    expect(body.indexOf(message)).toBeLessThan(body.indexOf("<input"));
    expect(body).toContain(error);
    expect(input(body)).toContain('aria-invalid="true"');
    expect(input(body)).not.toMatch(/value="[^"]/);
    expect(links(body)).toEqual(["/privacy", "/account"]);
  },
);

it("offers a new password in the message of a lock", () => {
  const { title, body } = show(failed("login_locked", m.error_login_locked()));

  expect(title).toBe("Error: Delete your account - Test Product");
  expect(body).toContain(m.error_login_locked());
  expect(body).toContain(m.forgot_password_title());
  expect(links(body)).toEqual(["/privacy", "/forgot-password", "/account"]);
});

it.each([
  ["over the limit", "too_many_requests", m.error_too_many_requests()],
  ["failed", "internal_error", m.delete_account_failed()],
])("says above the form why a try did not work: %s", (_, code, message) => {
  const { title, body } = show(failed(code, message));

  expect(title).toBe("Error: Delete your account - Test Product");
  expect(body).toContain("lucide-triangle-alert ");
  expect(body.indexOf(message)).toBeGreaterThan(-1);
  expect(body.indexOf(message)).toBeLessThan(body.indexOf("<input"));
  expect(links(body)).toEqual(["/privacy", "/account"]);
});
