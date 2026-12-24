import { expect, it, vi } from "vite-plus/test";
import { load } from "./+page.server.ts";

vi.mock("$app/env/private", () => ({ PRODUCT_NAME: "Test Product" }));

it("gives the page the configured product name", () => {
  expect(load()).toEqual({ productName: "Test Product" });
});
