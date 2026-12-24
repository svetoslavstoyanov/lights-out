import { readFileSync } from "node:fs";
import { join } from "node:path";
import { expect, it } from "vite-plus/test";
import { playerLanguages, testLanguage } from "./languages.ts";

const settings = join(import.meta.dirname, "../../project.inlang/settings.json");
const { locales } = JSON.parse(readFileSync(settings, "utf8")) as { locales: string[] };

it("offers players English only", () => {
  expect(playerLanguages).toEqual(["en"]);
});

it("offers every language of the translation settings except the test language", () => {
  expect([...playerLanguages, testLanguage].toSorted()).toEqual(locales.toSorted());
});
