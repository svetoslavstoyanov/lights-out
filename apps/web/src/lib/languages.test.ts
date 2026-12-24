import { expect, it } from "vite-plus/test";
import { playerLanguages } from "./languages.ts";

it("offers players English only", () => {
  expect(playerLanguages).toEqual(["en"]);
});
