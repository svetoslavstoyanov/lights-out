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
};

const show = (form: PageProps["form"] = null) =>
  render(Page, { props: { data, form, params: {} } });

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

it("leads to the deletion after everything else, apart from it", () => {
  const { body } = show();

  const link = /<p[^>]*data-sveltekit-preload-data="off"[^>]*><a href="\/account\/delete"/.exec(
    plain(body),
  );
  expect(link![0]).toContain("border-t");
  expect(link!.index).toBeGreaterThan(plain(body).indexOf("</form>"));
  expect(body).toContain(m.account_delete_link());
});
