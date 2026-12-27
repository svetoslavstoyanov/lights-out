import { beforeEach, expect, it, onTestFinished, vi } from "vite-plus/test";
import { correctAddress } from "./history.ts";

const kit = vi.hoisted(() => ({
  page: { url: new URL("https://example.com/log-in?next=/account") },
  goto: vi.fn<(url: string, options: object) => Promise<void>>(async () => {}),
}));
vi.mock("$app/state", () => ({ page: kit.page }));
vi.mock("$app/navigation", () => ({ goto: kit.goto }));

beforeEach(() => kit.goto.mockClear());

/** Shows this address in the browser. */
function showAddress(href: string) {
  vi.stubGlobal("location", { href });
  onTestFinished(() => void vi.unstubAllGlobals());
}

it("shows the address of the page to which the back button was redirected", async () => {
  showAddress("https://example.com/account");
  await correctAddress("popstate");

  expect(kit.goto.mock.calls).toEqual([[kit.page.url.href, { replace: true }]]);
});

it("does nothing when the address is right, or when SvelteKit has corrected it", async () => {
  showAddress(kit.page.url.href);
  await correctAddress("popstate");
  showAddress("https://example.com/account");
  await correctAddress("link");

  expect(kit.goto).not.toHaveBeenCalled();
});
