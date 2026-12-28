import { mkdirSync, mkdtempSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { dirname, join } from "node:path";
import { afterEach, beforeEach, expect, it } from "vite-plus/test";
import { findEmailTexts } from "./email-texts.ts";

let web: string;

function write(file: string, content: string) {
  const path = join(web, file);
  mkdirSync(dirname(path), { recursive: true });
  writeFileSync(path, content);
}

const writeMessages = (language: string, messages: object) =>
  write(`messages/${language}.json`, JSON.stringify(messages));

const english = {
  confirm_title: "Confirm your email address",
  email_confirm_subject: "Confirm your email address",
  email_confirm_text:
    "Someone signed up for {productName}.\n\n{link}\n\nThe link works for 24 hours.",
  email_footer: "{productName}",
};

beforeEach(() => {
  web = mkdtempSync(join(tmpdir(), "email-texts-"));
  writeMessages("en", english);
  writeMessages("de", { email_confirm_text: "Der Link gilt für 24 Stunden." });
  // The title of a page may be the same as the subject of an email.
  write("build/client/_app/page.js", "const title = () => `Confirm your email address`;");
});

afterEach(() => rmSync(web, { recursive: true }));

it("finds nothing when the browser gets only the texts of pages", () => {
  expect(findEmailTexts(web)).toEqual([]);
});

it.each([
  { language: "en", text: "a=e=>`Someone signed up for ${e?.productName}.\n\n${e?.link}`" },
  { language: "de", text: "a=()=>`Der Link gilt für 24 Stunden.`" },
])("names the text, its language and the file that has it: $language", ({ language, text }) => {
  write("build/client/_app/deep/mail.js", text);

  expect(findEmailTexts(web)).toEqual([
    `email_confirm_text in ${language}.json is in ${join("_app", "deep", "mail.js")}`,
  ]);
});

it("asks for a build when there is none", () => {
  rmSync(join(web, "build"), { recursive: true });

  expect(() => findEmailTexts(web)).toThrow("Build the web app first");
});

it("fails for an email that it could not find, because then nothing was checked", () => {
  writeMessages("en", { ...english, email_short_text: "{link}\nBye" });

  expect(() => findEmailTexts(web)).toThrow("email_short_text in en.json");
});
