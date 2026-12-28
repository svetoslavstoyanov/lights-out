import { render } from "svelte/server";
import { expect, it } from "vite-plus/test";
import type { PageProps } from "./$types";
import Page from "./+page.svelte";
import { m } from "#lib/paraglide/messages.js";

const data: PageProps["data"] = {
  productName: "Test Product",
  supportEmail: "support@example.com",
  appVersion: "1.2.3",
  versions: { terms: "2026-01-01", privacy: "2026-01-02" },
};
const failed: PageProps["form"] = {
  code: "too_many_requests",
  message: "Please wait",
  errors: { password: ["Again"], termsVersion: ["Changed"] },
  values: { email: "name@example.com", displayName: "Max-1", isAtLeast16: true, termsVersion: "" },
  versions: { terms: "2026-02-01", privacy: "2026-02-02" },
};

/** The page as the server sends it, which is all that a visitor without JavaScript has. */
function show(form: PageProps["form"]) {
  const { head, body } = render(Page, { props: { data, form, params: {} } });
  const input = (name: string) => body.match(new RegExp(`<input[^>]* name="${name}"[^>]*>`))![0];
  return { head, body, input };
}

it("sends the form without JavaScript, and leaves the checks to us", () => {
  const { head, body, input } = show(null);

  expect(body).toMatch(/<form method="POST" novalidate/);
  expect(head).toContain("<title>Sign up - Test Product</title>");
  expect(input("termsVersion")).toContain('value="2026-01-01"');
  expect(input("privacyVersion")).toContain('value="2026-01-02"');
  expect(body).not.toContain('aria-invalid="true"');
});

it("shows the answer after a try without JavaScript", () => {
  const { head, body, input } = show(failed);

  expect(head).toContain("<title>Error: Sign up - Test Product</title>");
  expect(body).toContain("Please wait");
  expect(input("email")).toMatch(
    /value="name@example.com".* aria-invalid="false"|aria-invalid="false".* value="name@example.com"/,
  );
  expect(input("displayName")).toContain('value="Max-1"');
  expect(input("password")).toContain('aria-invalid="true"');
  expect(input("password")).not.toMatch(/value="[^"]/);
  expect(body).toContain("Again");
  expect(input("isAtLeast16")).toMatch(/ checked=/);
  expect(input("accepted")).not.toMatch(/ checked=/);
  expect(body).toContain("Changed");
  // The versions that the visitor is asked to accept now.
  expect(input("termsVersion")).toContain('value="2026-02-01"');
  expect(input("privacyVersion")).toContain('value="2026-02-02"');
});

it("keeps the check mark for the versions that were accepted", () => {
  const values = { ...failed.values, termsVersion: "2026-02-01" };
  expect(show({ ...failed, values }).input("accepted")).toMatch(/ checked=/);
});

it("writes its texts from the translation files", () => {
  const { body } = show(null);
  for (const text of [m.form_all_required(), m.sign_up_email_hint(), m.sign_up_age()]) {
    expect(body).toContain(text);
  }
});

it("leads to the terms and the privacy policy in a new tab, from inside the sentence", () => {
  const { body } = show(null);
  const label = /<label[^>]*>(?:(?!<\/label>).)*I accept(?:(?!<\/label>).)*<\/label>/s.exec(
    body.replaceAll(/<!--.*?-->/g, ""),
  )![0];

  expect(label).toMatch(/<a href="\/terms" target="_blank"[^>]*>terms of use<\/a>/);
  expect(label).toMatch(/<a href="\/privacy" target="_blank"[^>]*>privacy policy<\/a>/);
  // The name of the checkbox is the sentence, without space that the marks of the links added.
  expect(label.replaceAll(/<[^>]*>/g, "").trim()).toBe(m.sign_up_accept());
});

it("offers to log in to whoever has an account", () => {
  const { body } = show(null);
  expect(body).toContain(m.sign_up_have_account());
  expect(body).toMatch(/<\/form>.*<a href="\/log-in"[^>]*>(<!--.*?-->)*Log in/s);
});
