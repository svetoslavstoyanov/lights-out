import { expect, it, vi } from "vite-plus/test";
import { legalVersions } from "#lib/legal.ts";
import { load } from "./+page.ts";

vi.mock("$app/env/public", () => ({ PRODUCT_DOMAIN: "example.com" }));

it("gives the page the domain of the product and the version of its text", () => {
  expect(load()).toEqual({ productDomain: "example.com", version: legalVersions.privacy });
});
