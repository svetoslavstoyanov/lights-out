import { createRawSnippet } from "svelte";
import { render } from "svelte/server";
import { expect, it, vi } from "vite-plus/test";
import Layout from "./+layout.svelte";
import { live } from "#lib/refresh.svelte.ts";

/** What the layout asks to be called during a navigation. */
const hooks = vi.hoisted(() => ({
  onNavigate: (_navigation: object) => {},
  afterNavigate: (_navigation: object) => {},
}));
/** The page that the layout is around. */
const page = vi.hoisted(() => ({
  route: { id: "/" as string | null },
  error: null as null | object,
}));
vi.mock("$app/state", () => ({ page }));
vi.mock("$app/navigation", () => ({
  onNavigate: (callback: (navigation: object) => void) => (hooks.onNavigate = callback),
  afterNavigate: (callback: (navigation: object) => void) => (hooks.afterNavigate = callback),
  goto: () => {},
}));

/** What the layout knows about the login, and how often it asks. */
const session = vi.hoisted(() => ({
  loggedIn: null as boolean | null,
  check: vi.fn<() => Promise<void>>(async () => {}),
}));
vi.mock("#lib/session-link.svelte.ts", () => ({ sessionLink: session }));

const data = {
  productName: "Test Product",
  supportEmail: "support@example.com",
  appVersion: "1.2.3",
};
const children = createRawSnippet(() => ({ render: () => "<h1>The page</h1>" }));
const show = () =>
  render(Layout, { props: { data, params: {}, children } }).body.replaceAll(/<!--.*?-->/g, "");
const body = show();

it("lets the browser open the licences, which are no page of the app", () => {
  expect(body).toMatch(
    /<span data-sveltekit-reload[^>]*>\s*<a href="\/licences\/third-party\.txt"/,
  );
});

it("empties the announcement before the page changes, so that a new page can fill it", () => {
  live.announcement = "About the page before";
  hooks.onNavigate({ type: "link" });
  expect(live.announcement).toBe("");

  // A page may say something after the navigation, before or after the layout is told.
  live.announcement = "About this page";
  hooks.afterNavigate({ type: "link" });
  expect(live.announcement).toBe("About this page");
});

it("does not let either header link load its page before the click", () => {
  expect(body).toMatch(/data-sveltekit-preload-data="false"/);
  expect(body).not.toContain('data-sveltekit-preload-data="off"');
});

it("asks who is logged in after every navigation, also the first", () => {
  session.check.mockClear();
  show();
  expect(session.check).not.toHaveBeenCalled();

  hooks.afterNavigate({ type: "enter" });
  hooks.afterNavigate({ type: "link" });

  expect(session.check).toHaveBeenCalledTimes(2);
});

it.each([
  [null, []],
  [true, ["/account"]],
  [false, ["/log-in"]],
])("shows the header link that fits %s", (loggedIn, links) => {
  session.loggedIn = loggedIn;
  const header = /<header[\s\S]*<\/header>/.exec(show())![0];
  session.loggedIn = null;

  expect([...header.matchAll(/href="(\/account|\/log-in)"/g)].map(([, href]) => href)).toEqual(
    links,
  );
});

// The part beside the form shows the tagline a second time.
const taglines = () => show().split("Practice. Qualify. Race.").length - 1;

it("has two parts for a page with a form, but never for an error page", () => {
  page.route.id = "/log-in";
  expect(taglines()).toBe(2);

  page.error = { message: "" };
  expect(taglines()).toBe(1);

  page.error = null;
  page.route.id = "/terms";
  expect(taglines()).toBe(1);
});
