import { render } from "svelte/server";
import { expect, it } from "vite-plus/test";
import type { PageProps } from "./$types";
import Page from "./+page.svelte";
import { m } from "#lib/paraglide/messages.js";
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
/** The addresses that the page leads to. */
const links = (body: string) => [...body.matchAll(/<a href="([^"]*)"/g)].map(([, href]) => href);

const failed = (code: string, message: string, errors: string[] = []): PageProps["form"] => ({
  code,
  message,
  errors: errors.length ? { displayName: errors } : {},
  values: { displayName: "Max-2" },
});

it.each([
  [
    "too short and of other characters",
    [
      m.error_field_display_name_too_short({ count: 3 }),
      m.error_field_display_name_invalid_characters(),
    ],
  ],
  ["taken", [m.error_field_taken()]],
])("shows at the field and above the form that the name is %s", (_, errors) => {
  const message = m.error_validation_failed();
  const { title, body } = show(failed("validation_failed", message, errors));

  expect(title).toBe("Error: Change your display name - Test Product");
  expect(body.indexOf(message)).toBeGreaterThan(-1);
  expect(body.indexOf(message)).toBeLessThan(body.indexOf('name="displayName"'));
  for (const error of errors) expect(body).toContain(error);
  expect(field(body)).toContain('aria-invalid="true"');
  expect(value(body)).toBe("Max-2");
  expect(links(body)).toEqual(["/account"]);
});

it.each([
  ["over the limit", "too_many_requests", m.error_too_many_requests()],
  ["failed", "internal_error", m.change_display_name_failed()],
])("says above the form why a try did not work: %s", (_, code, message) => {
  const { title, body } = show(failed(code, message));

  expect(title).toBe("Error: Change your display name - Test Product");
  expect(body).toContain("lucide-triangle-alert ");
  expect(body.indexOf(message)).toBeGreaterThan(-1);
  expect(body.indexOf(message)).toBeLessThan(body.indexOf('name="displayName"'));
  expect(field(body)).toContain('aria-invalid="false"');
  expect(value(body)).toBe("Max-2");
  expect(links(body)).toEqual(["/account"]);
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
