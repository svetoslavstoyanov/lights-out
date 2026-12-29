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

// Only the browser starts sending, so the test says when the form is sent.
const sending = vi.hoisted(() => ({ now: false }));
vi.mock("#lib/action-form.svelte.ts", async (load) => {
  const real = await load<typeof import("#lib/action-form.svelte.ts")>();
  return {
    createActionForm: (options: Parameters<typeof real.createActionForm>[0]) => {
      const form = real.createActionForm(options);
      return sending.now ? { send: form.send, busy: true, failure: undefined } : form;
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
  account: { displayName: "Max-1", email: "name@example.com" },
  passwordChanged: false,
  nameChanged: false,
};

/** What the address says that the player has just done. */
type Done = "passwordChanged" | "nameChanged" | undefined;

const show = (form: PageProps["form"] = null, done?: Done) =>
  render(Page, {
    props: { data: { ...data, ...(done && { [done]: true }) }, form, params: {} },
  });

const successes = [
  ["passwordChanged", "password was changed", m.account_password_changed()],
  ["nameChanged", "display name was saved", m.account_display_name_changed()],
] as const;

const logoutFailed: PageProps["form"] = {
  code: "internal_error",
  message: m.account_log_out_failed(),
  errors: {},
  values: {},
};

/** The page without the comments that Svelte puts between its parts. */
const plain = (body: string) => body.replaceAll(/<!--.*?-->/g, "");

it("shows the account and a form to log out that works without JavaScript", () => {
  const { head, body } = show();

  expect(head).toContain("<title>Your account - Test Product</title>");
  const list = /<dl[\s\S]*<\/dl>/.exec(plain(body))![0];
  expect([...list.matchAll(/<(dt|dd)[^>]*>([^<]*)</g)].map(([, tag, text]) => [tag, text])).toEqual(
    [
      ["dt", m.sign_up_display_name()],
      ["dd", "Max-1"],
      ["dt", m.form_email()],
      ["dd", "name@example.com"],
    ],
  );
  expect(body).toMatch(/<form method="POST"/);
  expect(body).not.toContain("action=");
  expect(body).toMatch(/<button type="submit"/);
  expect(body).toContain(m.account_log_out());
  expect(body).not.toContain(m.account_log_out_failed());
  expect(body).not.toContain('aria-disabled="true"');
});

it("cannot be sent again while it logs out", () => {
  sending.now = true;
  const { body } = show();

  expect(body).toMatch(/<button type="submit"[^>]*aria-disabled="true"/);
  expect(body).toContain(m.account_log_out_busy());
});

it("says above the account after a try without JavaScript that it failed", () => {
  const message = m.account_log_out_failed();
  const { head, body } = show({ code: "internal_error", message, errors: {}, values: {} });

  expect(head).toContain("<title>Error: Your account - Test Product</title>");
  expect(body).toContain("lucide-triangle-alert ");
  expect(body.indexOf(message)).toBeGreaterThan(-1);
  expect(body.indexOf(message)).toBeLessThan(body.indexOf("<dl"));
  expect(body).toContain("Max-1");
});

it("leads to the changes of the name and the password, between the account and the logout", () => {
  const body = plain(show().body);

  // Pointing at a link to a private page must not keep a session alive.
  const block =
    /<div[^>]*data-sveltekit-preload-data="off"[^>]*><p><a href="\/account\/display-name"[\s\S]*?<\/div>/.exec(
      body,
    )!;
  expect(block.index).toBeGreaterThan(body.indexOf("</dl>"));
  expect(block.index).toBeLessThan(body.indexOf("<form"));
  expect([...block[0].matchAll(/<a href="([^"]*)"[^>]*>([^<]*)</g)].map(([, ...a]) => a)).toEqual([
    ["/account/display-name", m.account_display_name_link()],
    ["/account/password", m.account_password_link()],
  ]);
  for (const [, , message] of successes) expect(body).not.toContain(message);
  expect(body).not.toContain("lucide-circle-check ");
});

it.each(successes)("says above the account after %s that the %s", (done, _, message) => {
  const { head, body } = show(null, done);

  expect(head).toContain("<title>Your account - Test Product</title>");
  expect(body).toContain("lucide-circle-check ");
  expect(body.indexOf(message)).toBeGreaterThan(-1);
  expect(body.indexOf(message)).toBeLessThan(body.indexOf("<dl"));
  // The page shows one message only.
  expect(body.match(/lucide-circle-check /g)).toHaveLength(1);
});

it.each(successes)("says only that the logout failed, also with %s", (done, _, message) => {
  const { body } = show(logoutFailed, done);

  expect(body).toContain(m.account_log_out_failed());
  expect(body).not.toContain(message);
});

it.each(successes)("keeps quiet about %s while the logout is retried", (done, _, message) => {
  sending.now = true;
  const { body } = show(logoutFailed, done);

  expect(body).not.toContain(message);
});

it.each([
  ["enter", "passwordChanged", ""],
  ["goto", "passwordChanged", m.account_password_changed()],
  ["popstate", "passwordChanged", m.account_password_changed()],
  ["enter", "nameChanged", ""],
  ["goto", "nameChanged", m.account_display_name_changed()],
  ["popstate", "nameChanged", m.account_display_name_changed()],
  ["goto", undefined, ""],
] as const)("announces after a navigation of type %s, with %s: %s", (type, done, announced) => {
  live.announcement = "";
  // The page is rendered only when its body is read.
  expect(show(null, done).body).toContain("<h1");
  hooks.afterNavigate({ type });
  expect(live.announcement).toBe(announced);
});

it("leads to the deletion after everything else, apart from it", () => {
  const { body } = show();

  const link = /<p[^>]*data-sveltekit-preload-data="off"[^>]*><a href="\/account\/delete"/.exec(
    plain(body),
  );
  expect(link![0]).toContain("border-t");
  expect(link!.index).toBeGreaterThan(plain(body).indexOf("</form>"));
  expect(body).toContain(m.account_delete_link());
});
