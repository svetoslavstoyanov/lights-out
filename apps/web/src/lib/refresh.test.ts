import { beforeEach, expect, it, vi } from "vite-plus/test";
import { live, refreshPage } from "./refresh.svelte.ts";

const status = new URL("http://localhost/status");
const home = new URL("http://localhost/");
const app = vi.hoisted(() => ({
  page: {} as { url: URL; error: object | null },
  navigating: {} as { to: object | null },
  refreshAll: vi.fn<() => Promise<void>>(),
}));
vi.mock("$app/navigation", () => ({ refreshAll: () => app.refreshAll() }));
vi.mock("$app/state", () => ({ page: app.page, navigating: app.navigating }));

beforeEach(() => {
  Object.assign(app.page, { url: status, error: null });
  app.navigating.to = null;
  live.announcement = "";
  app.refreshAll.mockResolvedValue();
});

it("announces that it is busy, until the page has its new data", async () => {
  let during;
  app.refreshAll.mockImplementation(async () => {
    during = { ...live };
  });
  expect(live.refreshing).toBe(false);

  expect(await refreshPage("Checking…")).toBe("shown");

  expect(during).toEqual({ announcement: "Checking…", refreshing: true });
  expect(live.refreshing).toBe(false);
});

it("says when the refresh ended in an error page, which SvelteKit does not", async () => {
  app.refreshAll.mockImplementation(async () => {
    app.page.error = { status: 500 };
  });
  expect(await refreshPage("Checking…")).toBe("failed");

  // Trying again on the error page.
  app.refreshAll.mockImplementation(async () => {
    app.page.error = null;
  });
  expect(await refreshPage("Trying again…")).toBe("shown");
});

it("says when the visitor has gone to another page, or is on the way there", async () => {
  app.refreshAll.mockImplementationOnce(async () => {
    app.page.url = home;
  });
  expect(await refreshPage("Checking…")).toBe("left");

  app.refreshAll.mockImplementationOnce(async () => {
    app.navigating.to = { url: status };
  });
  expect(await refreshPage("Checking…")).toBe("left");
});

it("is not busy any more after an unexpected failure", async () => {
  app.refreshAll.mockRejectedValue(new Error("failed"));

  await expect(refreshPage("Checking…")).rejects.toThrow("failed");
  expect(live.refreshing).toBe(false);
});
