import { render } from "svelte/server";
import { expect, it } from "vite-plus/test";
import type { PageProps } from "./$types";
import Page from "./+page.svelte";
import { m } from "#lib/paraglide/messages.js";

type Link = PageProps["data"]["link"];

/** The page as the server sends it, which is all that a visitor without JavaScript has. */
function show(link: Link, form: PageProps["form"] = null) {
  const data = {
    productName: "Test Product",
    supportEmail: "support@example.com",
    appVersion: "1.2.3",
    link,
  };
  const { head, body } = render(Page, { props: { data, form, params: {} } });
  return { title: /<title>(.*)<\/title>/.exec(head)?.[1], body };
}

const failed = (code: string): PageProps["form"] => ({
  code,
  message: "Please wait",
  errors: {},
  values: {},
});

/** The addresses that the page leads to. */
const links = (body: string) => [...body.matchAll(/<a href="([^"]*)"/g)].map(([, href]) => href);

it("sends the password without JavaScript, to the address with the token", () => {
  const { title, body } = show("valid");

  // Without `action`, the browser sends it to the address of the page.
  expect(body).toMatch(/<form method="POST" novalidate/);
  expect(body).not.toContain("action=");
  expect(title).toBe("Confirm your email address - Test Product");
  expect(body).toContain(m.confirm_email_text());
});

it.each([
  ["wrong_password", ["/sign-up"]],
  ["login_locked", ["/sign-up"]],
  ["too_many_requests", []],
])("shows why a try failed: %s", (code, expected) => {
  const { title, body } = show("valid", failed(code));

  expect(title).toBe("Error: Confirm your email address - Test Product");
  expect(body).toContain("Please wait");
  expect(body).toContain('aria-invalid="false"');
  expect(links(body)).toEqual(expected);
});

const reasons: [Link, string, string[]][] = [
  ["used", m.confirm_email_link_used(), ["/log-in", "/confirm-email/new"]],
  ["replaced", m.error_link_replaced(), ["/confirm-email/new"]],
  ["expired", m.error_link_expired(), ["/confirm-email/new"]],
  ["unknown", m.confirm_email_link_unknown(), ["/confirm-email/new", "/sign-up"]],
];

it.each(reasons)("says the same about a link that is %s, before and after sending", (...one) => {
  const [link, text, expected] = one;
  const opened = show(link);

  expect(opened.title).toBe("This link does not work - Test Product");
  expect(opened.body).toContain(text);
  expect(opened.body).not.toContain("<form");
  expect(links(opened.body)).toEqual(expected);
  expect(show("valid", { link })).toEqual(opened);
});
