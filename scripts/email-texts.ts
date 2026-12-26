// Checks that no text of an email reaches the browser: node scripts/email-texts.ts
// Emails are written by the API from the same message files as the pages. The build leaves out
// messages that no page uses, and this shows it. It reads the production build in apps/web, so build
// the web app first. It needs no settings and no running server.
import { existsSync, readdirSync, readFileSync } from "node:fs";
import { join, relative } from "node:path";
import { runCommand } from "./programs.ts";
import { root } from "./settings.ts";

const isEmail = (name: string) => name.startsWith("email_");

// Shorter parts could be in a script by chance.
const shortest = 12;

/** What a script has of a message in one piece: all between its placeholders, line breaks and quotes. */
const findParts = (text: string) =>
  text
    .split(/\{[^}]*\}|[\n"'`\\$]/)
    .map((part) => part.trim())
    .filter((part) => part.length >= shortest);

/** One line for each text of an email in a file that the browser can get. */
export function findEmailTexts(web: string): string[] {
  const client = join(web, "build/client");
  if (!existsSync(client)) {
    throw new Error("There is no production build. Build the web app first.");
  }
  const messages = readdirSync(join(web, "messages")).flatMap((file) =>
    Object.entries(
      JSON.parse(readFileSync(join(web, "messages", file), "utf8")) as Record<string, unknown>,
    ).map(([name, message]) => ({ name, file, text: JSON.stringify(message), message })),
  );
  // A page may say the same as an email, such as its subject.
  const pages = messages.filter(({ name }) => !isEmail(name)).map(({ text }) => text);
  const emails = messages.flatMap(({ name, file, message }) => {
    if (!isEmail(name) || typeof message !== "string") return [];
    const parts = findParts(message).filter((part) => !pages.some((text) => text.includes(part)));
    if (parts.length === 0 && name.endsWith("_text")) {
      throw new Error(`${name} in ${file} has no part that tells it from the texts of pages.`);
    }
    return [{ name, file, parts }];
  });

  return readdirSync(client, { recursive: true, withFileTypes: true })
    .filter((entry) => entry.isFile() && !/\.(br|gz|woff2)$/.test(entry.name))
    .flatMap((entry) => {
      const path = join(entry.parentPath, entry.name);
      const content = readFileSync(path, "utf8");
      return emails
        .filter(({ parts }) => parts.some((part) => content.includes(part)))
        .map(({ name, file }) => `${name} in ${file} is in ${relative(client, path)}`);
    });
}

if (import.meta.main) {
  await runCommand(async () => {
    const found = findEmailTexts(join(root, "apps/web"));
    if (found.length > 0) {
      throw new Error(["The browser gets texts of emails:", ...found].join("\n"));
    }
    console.log("No text of an email reaches the browser.");
  });
}
