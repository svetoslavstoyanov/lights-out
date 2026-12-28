import { render } from "svelte/server";
import { expect, it } from "vite-plus/test";
import Page from "./+page.svelte";

/** The page as the server sends it, which is all that a player without JavaScript has. */
function show(email: string | undefined) {
  const data = {
    productName: "Test Product",
    supportEmail: "support@example.com",
    appVersion: "1.2.3",
    email,
  };
  return render(Page, { props: { data, form: null, params: {} } }).body;
}

const names = (body: string) => [...body.matchAll(/<input[^>]* name="(\w+)"/g)].map(([, n]) => n);

it("tells a password manager the address of the account, without showing or sending it", () => {
  const body = show("name@example.com");

  // The first input of the form.
  const [input] = /<input[^>]*>/.exec(body)!;
  for (const part of ['type="email"', 'autocomplete="username"', 'value="name@example.com"']) {
    expect(input).toContain(part);
  }
  expect(input).toMatch(/ hidden/);
  expect(input).toMatch(/ readonly/);
  expect(names(body)).toEqual(["currentPassword", "newPassword"]);
});

it("keeps the form when the address could not be loaded", () => {
  const body = show(undefined);

  expect(body).not.toContain('type="email"');
  expect(names(body)).toEqual(["currentPassword", "newPassword"]);
});
