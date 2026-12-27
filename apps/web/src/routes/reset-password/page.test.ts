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

/** The addresses that the page leads to. */
const links = (body: string) => [...body.matchAll(/<a href="([^"]*)"/g)].map(([, href]) => href);

it("sends the password without JavaScript, to the address with the token", () => {
  const { title, body } = show("valid");

  // Without `action`, the browser sends it to the address of the page.
  expect(body).toMatch(/<form method="POST" novalidate/);
  expect(body).not.toContain("action=");
  expect(body).toMatch(/<input[^>]* autocomplete="new-password"/);
  expect(title).toBe("Set a new password - Test Product");
});

it("shows why a try failed", () => {
  const { title, body } = show("valid", {
    code: "validation_failed",
    message: "Please check",
    errors: { password: ["Too common"] },
    values: {},
  });

  expect(title).toBe("Error: Set a new password - Test Product");
  expect(body).toContain("Please check");
  expect(body).toContain("Too common");
  expect(body).toContain('aria-invalid="true"');
});

const reasons: [Link, string, string[]][] = [
  ["used", m.reset_password_link_used(), ["/log-in", "/forgot-password"]],
  ["replaced", m.error_link_replaced(), ["/forgot-password"]],
  ["expired", m.error_link_expired(), ["/forgot-password"]],
  ["unknown", m.reset_password_link_unknown(), ["/forgot-password"]],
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
