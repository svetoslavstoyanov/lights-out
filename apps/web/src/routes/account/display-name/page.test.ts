import { render } from "svelte/server";
import { beforeEach, expect, it, vi } from "vite-plus/test";
import type { PageProps } from "./$types";
import Page from "./+page.svelte";
import { m } from "#lib/paraglide/messages.js";

// Only the browser starts sending, so the test says when the form is sent.
const sending = vi.hoisted(() => ({ now: false }));
vi.mock("#lib/action-form.svelte.ts", async (load) => {
  const real = await load<typeof import("#lib/action-form.svelte.ts")>();
  return {
    createActionForm: (options: Parameters<typeof real.createActionForm>[0]) => {
      const form = real.createActionForm(options);
      if (!sending.now) return form;
      const { send, values } = form;
      const controls = { displayName: { busy: true, errors: [] } };
      return { send, values, controls, busy: true, failure: undefined };
    },
  };
});
beforeEach(() => {
  sending.now = false;
});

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
/** The addresses that the page leads to. */
const links = (body: string) => [...body.matchAll(/<a href="([^"]*)"/g)].map(([, href]) => href);

const failed = (code: string, message: string, errors: string[] = []): PageProps["form"] => ({
  code,
  message,
  errors: errors.length ? { displayName: errors } : {},
  values: { displayName: "Max-2" },
});

it("shows a form with the current name, between its text and the link back", () => {
  const { title, body } = show();

  expect(title).toBe("Change your display name - Test Product");
  const inOrder = [
    `${m.change_display_name_title()}</h1>`,
    m.change_display_name_text(),
    "<form ",
    m.sign_up_display_name(),
    m.sign_up_display_name_hint(),
    'name="displayName"',
    m.change_display_name_submit(),
    "</form>",
    m.delete_account_back(),
  ].map((part) => body.indexOf(part));
  expect(inOrder).not.toContain(-1);
  expect(inOrder).toEqual(inOrder.toSorted((a, b) => a - b));
  // It works without JavaScript.
  expect(body).toMatch(/<form method="POST" novalidate/);
  expect(body).not.toContain("action=");
  expect(value(body)).toBe("Max-1");
  expect(field(body)).toContain('autocomplete="nickname"');
  expect(field(body)).toContain("required");
  expect(field(body)).toContain('aria-invalid="false"');
  expect(field(body)).not.toContain("maxlength");
  expect(body).not.toContain(m.form_all_required());
  expect(body).toMatch(/<button type="submit"/);
  expect(body).not.toContain('aria-disabled="true"');
  expect(body).not.toContain("lucide-triangle-alert ");
  // The button is as wide as its text, and on small screens as the column.
  expect(body).toMatch(/<div class="flex flex-col sm:flex-row"><button type="submit"/);
  expect(links(body)).toEqual(["/account"]);
  // Pointing at the link back must not keep a session alive.
  expect(body).toMatch(/data-sveltekit-preload-data="off"[^>]*><a href="\/account"/);
});

it.each([
  ["empty", [m.error_field_required()]],
  ["too short", [m.error_field_display_name_too_short({ count: 3 })]],
  ["too long", [m.error_field_display_name_too_long({ count: 20 })]],
  ["of other characters", [m.error_field_display_name_invalid_characters()]],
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
  ["over the limit, with a time", "too_many_requests", "Please try again in 12 minutes."],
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

it("cannot be changed or sent again while it saves", () => {
  sending.now = true;
  const { body } = show();

  expect(field(body)).toContain("readonly");
  expect(body).toMatch(/<button type="submit"[^>]*aria-disabled="true"/);
  expect(body).toContain(m.reset_password_busy());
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
