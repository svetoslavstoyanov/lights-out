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
      const busy = { busy: true, errors: [] };
      const controls = { currentPassword: busy, newPassword: busy };
      return { send, values, controls, busy: true, failure: undefined };
    },
  };
});
beforeEach(() => {
  sending.now = false;
});

/** The page as the server sends it, which is all that a player without JavaScript has. */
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

it("shows an empty form that works without JavaScript, between its text and the link back", () => {
  const { title, body } = show();

  expect(title).toBe("Change your password - Test Product");
  const inOrder = [
    `${m.change_password_title()}</h1>`,
    m.change_password_text(),
    "<form ",
    m.form_all_required(),
    m.change_password_current(),
    m.reset_password_new(),
    m.form_password_hint(),
    m.reset_password_submit(),
    "</form>",
    m.delete_account_back(),
  ].map((part) => body.indexOf(part));
  expect(inOrder).not.toContain(-1);
  expect(inOrder).toEqual(inOrder.toSorted((a, b) => a - b));
  expect(body).toMatch(/<form method="POST" novalidate/);
  expect(body).not.toContain("action=");
  expect(names(body)).toEqual(fields);
  for (const name of fields) {
    expect(input(body, name)).toContain('type="password"');
    expect(input(body, name)).toContain("required");
    expect(input(body, name)).toContain('aria-invalid="false"');
  }
  expect(input(body, "currentPassword")).toContain('autocomplete="current-password"');
  expect(input(body, "newPassword")).toContain('autocomplete="new-password"');
  expect(body).toMatch(/<button type="submit"/);
  expect(body).not.toContain('aria-disabled="true"');
  expect(body).not.toContain("lucide-triangle-alert ");
  expect(links(body)).toEqual(["/account"]);
  // Pointing at the link back must not keep a session alive.
  expect(body).toMatch(/data-sveltekit-preload-data="off"[^>]*><a href="\/account"/);
});

it("tells a password manager the address of the account, without showing or sending it", () => {
  const { body } = show();

  // The first input of the form.
  const [first] = /<input[^>]*>/.exec(body)!;
  for (const part of ['type="email"', 'autocomplete="username"', 'value="name@example.com"']) {
    expect(first).toContain(part);
  }
  expect(first).toMatch(/ hidden/);
  expect(first).toMatch(/ readonly/);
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
  ["currentPassword", "empty", m.error_field_required()],
  ["currentPassword", "too long", m.error_field_password_too_long({ count: 128 })],
  ["currentPassword", "wrong", m.change_password_wrong_password()],
  ["newPassword", "empty", m.error_field_required()],
  ["newPassword", "too short", m.error_field_password_too_short({ count: 12 })],
  ["newPassword", "too long", m.error_field_password_too_long({ count: 128 })],
  ["newPassword", "of other characters", m.error_field_password_invalid_characters()],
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
  ["over the limit, with a time", "too_many_requests", "Please try again in 12 minutes."],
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

it("cannot be changed or sent again while it saves", () => {
  sending.now = true;
  const { body } = show();

  for (const name of fields) expect(input(body, name)).toContain("readonly");
  expect(body).toMatch(/<button type="submit"[^>]*aria-disabled="true"/);
  expect(body).toContain(m.reset_password_busy());
});
