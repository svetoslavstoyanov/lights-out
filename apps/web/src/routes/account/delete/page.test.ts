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
      const controls = { password: { busy: true, errors: [] } };
      return { send, values, controls, busy: true, failure: undefined };
    },
  };
});
beforeEach(() => {
  sending.now = false;
});

const data: PageProps["data"] = {
  productName: "Test Product",
  supportEmail: "support@example.com",
  appVersion: "1.2.3",
};

/** The page as the server sends it, without the comments that Svelte puts between its parts. */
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
/** The texts of the elements with this name. */
const texts = (body: string, tag: string) =>
  [...body.matchAll(new RegExp(`<${tag}[^>]*>([^<]*)</${tag}>`, "g"))].map(([, text]) => text);
const input = (body: string) => /<input[^>]*name="password"[^>]*>/.exec(body)![0];

it("says what is removed and what is kept, and has a form that works without JavaScript", () => {
  const { title, body } = show();

  expect(title).toBe("Delete your account - Test Product");
  expect(body).toContain(m.delete_account_warning());
  expect(body).toContain("lucide-flag ");
  expect(texts(body, "h2")).toEqual([
    m.delete_account_removed_title(),
    m.delete_account_kept_title(),
  ]);
  expect(texts(body, "li")).toEqual([
    m.delete_account_removed_details(),
    m.delete_account_removed_settings(),
    m.delete_account_removed_sessions(),
    m.delete_account_removed_links(),
    m.delete_account_kept_records(),
    m.delete_account_kept_id(),
    m.delete_account_kept_backups(),
    m.delete_account_kept_limits(),
  ]);
  expect(body).toContain(m.delete_account_privacy());
  expect(links(body)).toEqual(["/privacy", "/account"]);
  // Pointing at the link back must not keep a session alive.
  expect(body).toMatch(/data-sveltekit-preload-data="off"[^>]*><a href="\/account"/);

  expect(body).toMatch(/<form method="POST" novalidate/);
  expect(body).not.toContain("action=");
  expect(input(body)).toContain('type="password"');
  expect(input(body)).toContain('autocomplete="current-password"');
  expect(input(body)).toContain("required");
  expect(input(body)).toContain('aria-invalid="false"');
  expect(body).toContain(m.delete_account_password_hint());
  expect(body).toMatch(/<button type="submit"[^>]*border-destructive/);
  expect(body).toContain("lucide-trash-2 ");
  expect(body).toContain(m.delete_account_submit());
  expect(body).not.toContain('aria-disabled="true"');
});

it.each([
  ["empty", m.error_field_required()],
  ["too long", m.error_field_password_too_long({ count: 128 })],
  ["wrong", m.delete_account_wrong_password()],
])("shows at the field and above the form that the password is %s", (_, error) => {
  const message = m.error_validation_failed();
  const { title, body } = show(failed("validation_failed", message, { password: [error] }));

  expect(title).toBe("Error: Delete your account - Test Product");
  expect(body.indexOf(message)).toBeGreaterThan(-1);
  expect(body.indexOf(message)).toBeLessThan(body.indexOf("<input"));
  expect(body).toContain(error);
  expect(input(body)).toContain('aria-invalid="true"');
  expect(input(body)).not.toMatch(/value="[^"]/);
  expect(links(body)).toEqual(["/privacy", "/account"]);
});

it("offers a new password in the message of a lock", () => {
  const { title, body } = show(failed("login_locked", m.error_login_locked()));

  expect(title).toBe("Error: Delete your account - Test Product");
  expect(body).toContain(m.error_login_locked());
  expect(body).toContain(m.forgot_password_title());
  expect(links(body)).toEqual(["/privacy", "/forgot-password", "/account"]);
});

it.each([
  ["over the limit, with a time", "too_many_requests", "Please try again in 12 minutes."],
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

it("cannot be changed or sent again while it deletes", () => {
  sending.now = true;
  const { body } = show();

  expect(input(body)).toContain("readonly");
  expect(body).toMatch(/<button type="submit"[^>]*aria-disabled="true"/);
  expect(body).toContain(m.delete_account_busy());
});
