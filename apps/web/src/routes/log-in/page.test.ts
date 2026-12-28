import { render } from "svelte/server";
import { beforeEach, expect, it, vi } from "vite-plus/test";
import type { PageProps } from "./$types";
import Page from "./+page.svelte";
import { m } from "#lib/paraglide/messages.js";
import { live } from "#lib/refresh.svelte.ts";

const hooks = vi.hoisted(() => ({ afterNavigate: (_navigation: object) => {} }));
vi.mock("$app/navigation", async (load) => ({
  ...(await load<typeof import("$app/navigation")>()),
  afterNavigate: (callback: (navigation: object) => void) => (hooks.afterNavigate = callback),
}));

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

interface Opening {
  confirmed?: boolean;
  reset?: boolean;
  needed?: boolean;
  form?: PageProps["form"];
}

/** The page as the server sends it, which is all that a visitor without JavaScript has. */
function show({ confirmed = false, reset = false, needed = false, form = null }: Opening = {}) {
  const data = {
    productName: "Test Product",
    supportEmail: "support@example.com",
    appVersion: "1.2.3",
    confirmed,
    reset,
    needed,
  };
  const { head, body } = render(Page, { props: { data, form, params: {} } });
  return { title: /<title>(.*)<\/title>/.exec(head)?.[1], body };
}

const failed = (code: string, errors: Record<string, string[]> = {}): PageProps["form"] => ({
  code,
  message: "Please wait",
  errors,
  values: { email: "name@example.com", stayLoggedIn: true },
});

/** The addresses that the page leads to. */
const links = (body: string) => [...body.matchAll(/<a href="([^"]*)"/g)].map(([, href]) => href);
/** The opening tag of the input with this name. */
const input = (body: string, name: string) =>
  new RegExp(`<input[^>]*name="${name}"[^>]*>`).exec(body)![0];

it("shows an empty form that works without JavaScript", () => {
  const { title, body } = show();

  expect(title).toBe("Log in - Test Product");
  // Without `action`, the browser sends it to the address of the page, with `next` and `done`.
  expect(body).toMatch(/<form method="POST" novalidate/);
  expect(body).not.toContain("action=");
  expect(input(body, "email")).toContain('type="email"');
  expect(input(body, "email")).toContain('autocomplete="username"');
  expect(input(body, "password")).toContain('autocomplete="current-password"');
  for (const name of ["email", "password"]) {
    expect(input(body, name)).toContain("required");
    expect(input(body, name)).toContain('aria-invalid="false"');
  }
  expect(input(body, "stayLoggedIn")).not.toContain("required");
  expect(input(body, "stayLoggedIn")).not.toContain("checked=");
  expect(body).toContain(m.log_in_stay());
  expect(body).toContain(m.log_in_no_account());
  expect(body).toContain(m.log_in_forgot());
  expect(links(body)).toEqual(["/forgot-password", "/sign-up"]);
  expect(body).not.toContain(m.log_in_confirmed());
  expect(body).not.toContain(m.log_in_needed());
});

it.each([
  ["after confirming", { confirmed: true }, m.log_in_confirmed(), "lucide-circle-check "],
  ["after a reset", { reset: true }, m.log_in_reset(), "lucide-circle-check "],
  ["for the account page", { needed: true }, m.log_in_needed(), "lucide-info "],
  [
    "after a reset, for the account page",
    { reset: true, needed: true },
    m.log_in_reset(),
    "lucide-circle-check ",
  ],
  ["for both", { confirmed: true, needed: true }, m.log_in_confirmed(), "lucide-circle-check "],
])("says why the visitor is here: %s", (_, opening, text, icon) => {
  const { title, body } = show(opening);

  expect(title).toBe("Log in - Test Product");
  expect(body).toContain(text);
  expect(body).toContain(icon);
  const all = [m.log_in_confirmed(), m.log_in_reset(), m.log_in_needed()];
  expect(all.filter((one) => body.includes(one))).toEqual([text]);
});

it.each([
  ["invalid_credentials", ["/confirm-email/new", "/forgot-password", "/sign-up"]],
  ["login_locked", ["/forgot-password", "/forgot-password", "/sign-up"]],
  ["too_many_requests", ["/forgot-password", "/sign-up"]],
  ["service_unavailable", ["/forgot-password", "/sign-up"]],
  ["internal_error", ["/forgot-password", "/sign-up"]],
])("shows only why a try failed, and keeps the address and the choice: %s", (code, expected) => {
  const { title, body } = show({ reset: true, needed: true, form: failed(code) });

  expect(title).toBe("Error: Log in - Test Product");
  expect(body).toContain("Please wait");
  expect(body).not.toContain(m.log_in_reset());
  expect(body).not.toContain(m.log_in_needed());
  expect(links(body)).toEqual(expected);
  expect(input(body, "email")).toContain('value="name@example.com"');
  expect(input(body, "password")).not.toMatch(/value="[^"]/);
  expect(input(body, "stayLoggedIn")).toContain("checked");
});

it("offers a new password in the message of a lock", () => {
  const { body } = show({ form: failed("login_locked") });

  expect(body).toContain(m.forgot_password_title());
});

it("shows the errors at their fields", () => {
  const form = failed("validation_failed", { email: ["Wrong email"], password: ["No password"] });
  const { title, body } = show({ form });

  expect(title).toBe("Error: Log in - Test Product");
  expect(input(body, "email")).toContain('aria-invalid="true"');
  expect(input(body, "password")).toContain('aria-invalid="true"');
  expect(body).toContain("Wrong email");
  expect(body).toContain("No password");
  expect(links(body)).toEqual(["/forgot-password", "/sign-up"]);
});

it("cannot be changed while it is sent", () => {
  sending.now = true;
  const { body } = show();

  expect(input(body, "email")).toContain("readonly");
  expect(input(body, "password")).toContain("readonly");
  expect(input(body, "stayLoggedIn")).toContain('aria-disabled="true"');
  expect(body).toMatch(/<button type="submit"[^>]*aria-disabled="true"/);
  expect(body).toContain(m.log_in_busy());
});

it.each([
  ["enter", ""],
  ["link", m.log_in_needed()],
  ["goto", m.log_in_needed()],
])("announces why to log in after a navigation of type %s as %j", (type, announced) => {
  live.announcement = "";
  show({ needed: true });
  hooks.afterNavigate({ type });
  expect(live.announcement).toBe(announced);
});
