import { expect, it, vi } from "vite-plus/test";
import { load } from "./+layout.ts";

vi.mock("$app/env/public", () => ({
  PRODUCT_NAME: "Test Product",
  SUPPORT_EMAIL: "support@example.com",
  APP_VERSION: "1.2.3",
}));

it("gives every page the product name, the support address and the version of the app", () => {
  expect(load()).toEqual({
    productName: "Test Product",
    supportEmail: "support@example.com",
    appVersion: "1.2.3",
  });
});
