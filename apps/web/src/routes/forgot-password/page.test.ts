import { render } from "svelte/server";
import { beforeEach, expect, it, vi } from "vite-plus/test";
import type { PageProps } from "./$types";
import Page from "./+page.svelte";
import { m } from "#lib/paraglide/messages.js";

// Only the browser starts sending, so the test says when a form is sent.
const sending = vi.hoisted(() => ({ now: false }));
vi.mock("#lib/action-form.svelte.ts", async (load) => {
  const real = await load<typeof import("#lib/action-form.svelte.ts")>();
  return {
    createActionForm: (options: Parameters<typeof real.createActionForm>[0]) => {
      const form = real.createActionForm(options);
      if (!sending.now) return form;
      const controls = Object.fromEntries(
        Object.keys(form.controls).map((name) => [name, { busy: true, errors: [] }]),
      );
      const { send, values } = form;
      return { send, values, controls, busy: true, failure: undefined };
    },
  };
});
beforeEach(() => {
  sending.now = false;
});

const data = {
  productName: "Test Product",
  supportEmail: "support@example.com",
  appVersion: "1.2.3",
};
const values = { email: "name@example.com" };

/** The page as the server sends it, which is all that a visitor without JavaScript has. */
function show(form: PageProps["form"]) {
  const { head, body } = render(Page, { props: { data, form, params: {} } });
  const input = /<input[^>]* name="email"[^>]*>/.exec(body)![0];
  return { title: /<title>(.*)<\/title>/.exec(head)?.[1], body, input };
}

it("asks for the address, and sends it without JavaScript", () => {
  const { title, body } = show(null);

  expect(title).toBe("Reset your password - Test Product");
  expect(body).toMatch(/<form method="POST" novalidate/);
  expect(body).toContain(m.forgot_password_text());
  expect(body).not.toContain(m.forgot_password_sent());
  expect(body).not.toContain(m.no_email_title());
});

it("says after sending what happens next, and keeps the form with the address", () => {
  const { title, body, input } = show({ sent: true, values });

  expect(title).toBe("Check your email - Test Product");
  expect(body).toContain(m.forgot_password_title());
  expect(body).toContain(m.forgot_password_sent());
  expect(input).toContain('value="name@example.com"');
  expect(input).toContain('aria-invalid="false"');
  // The third item is shown to everyone, because the page does not know who has an account.
  expect(body).toContain(m.no_email_title());
  expect(body).toContain(m.forgot_password_no_account());
  expect(body.match(/<li/g)).toHaveLength(3);
  expect([...body.matchAll(/<a href="([^"]*)"/g)].map(([, href]) => href)).toEqual(["/sign-up"]);
});

it("shows why a try failed", () => {
  const { title, body, input } = show({
    code: "validation_failed",
    message: "Please check",
    errors: { email: ["Wrong address"] },
    values,
  });

  expect(title).toBe("Error: Reset your password - Test Product");
  expect(body).toContain("Please check");
  expect(body).toContain("Wrong address");
  expect(input).toContain('value="name@example.com"');
  expect(input).toContain('aria-invalid="true"');
  expect(body).not.toContain(m.forgot_password_sent());
});

it("shows why a try failed above the form, when no field is wrong", () => {
  const { title, body, input } = show({
    code: "too_many_requests",
    message: "Please wait",
    errors: {},
    values,
  });

  expect(title).toBe("Error: Reset your password - Test Product");
  expect(body).toContain("Please wait");
  expect(input).toContain('value="name@example.com"');
  expect(input).toContain('aria-invalid="false"');
  expect(body).not.toContain(m.no_email_title());
});

it("cannot be changed while it is sent, and says no longer that an email is on its way", () => {
  sending.now = true;
  const { title, body, input } = show({ sent: true, values });

  expect(title).toBe("Reset your password - Test Product");
  expect(input).toContain("readonly");
  expect(body).toMatch(/<button type="submit"[^>]*aria-disabled="true"/);
  expect(body).toContain(m.confirm_email_new_busy());
  expect(body).not.toContain(m.forgot_password_sent());
  expect(body).not.toContain(m.no_email_title());
});
