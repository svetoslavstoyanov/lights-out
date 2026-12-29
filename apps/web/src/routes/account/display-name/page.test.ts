import { render } from "svelte/server";
import { expect, it } from "vite-plus/test";
import type { PageProps } from "./$types";
import Page from "./+page.svelte";
import { m } from "#lib/paraglide/messages.js";

/** The page as the server sends it, which is all that a player without JavaScript has. */
function show(form: PageProps["form"] = null, displayName: string | undefined = "Max-1") {
  const data = {
    productName: "Test Product",
    supportEmail: "support@example.com",
    appVersion: "1.2.3",
    displayName,
  };
  const { head, body } = render(Page, { props: { data, form, params: {} } });
  return {
    title: /<title>(.*)<\/title>/.exec(head)?.[1],
    // Without the comments that Svelte puts between its parts.
    body: body.replaceAll(/<!--.*?-->/g, ""),
  };
}

const field = (body: string) => /<input[^>]*name="displayName"[^>]*>/.exec(body)![0];
const value = (body: string) => / value="([^"]*)"/.exec(field(body))?.[1] ?? "";

it("has a form with the current name that works without JavaScript", () => {
  const { title, body } = show();

  expect(title).toBe("Change your display name - Test Product");
  expect(body).toMatch(/<form method="POST" novalidate/);
  expect(body).not.toContain("action=");
  expect(value(body)).toBe("Max-1");
  expect(field(body)).toContain('autocomplete="nickname"');
  expect(field(body)).not.toContain("maxlength");
  expect(body).toMatch(/<button type="submit"/);
});

// After a failed try, the current name must not take the place of what was typed.
it.each([
  ["another name", "_é", "Max-1"],
  ["nothing", "", "Max-1"],
  ["a name, when the current one could not be loaded", "Max-2", undefined],
])("keeps %s in the field, and says why above it", (_, typed, current) => {
  const message = m.error_validation_failed();
  const errors = { displayName: [m.error_field_required()] };
  const form = { code: "validation_failed", message, errors, values: { displayName: typed } };
  const { title, body } = show(form, current);

  expect(title).toBe("Error: Change your display name - Test Product");
  expect(value(body)).toBe(typed);
  expect(field(body)).toContain('aria-invalid="true"');
  expect(body).toContain(m.error_field_required());
  expect(body.indexOf(message)).toBeLessThan(body.indexOf('name="displayName"'));
});
