// Makes the test language en-XA from the English texts: node scripts/test-language.ts
import { readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";

interface MessageWithVariants {
  /** The text for each case, such as `countPlural=one`. */
  match: Record<string, string>;
}

interface Messages {
  [name: string]: string | MessageWithVariants[] | Messages;
}

const plain = "ACDEGHIJKLNORSTUWYZacdeghijklnorstuwyz";
const accented = "ÁĆĎÉĜĤÍĴĶĹŃÖŔŠŢÚŴÝŽáćďéĝĥíĵķĺńöŕšţúŵýž";

// Escaped braces and backslashes, then placeholders and markup. A quoted option may contain "}".
const syntax = /\\[\\{}]|\{(?:\|(?:\\.|[^\\|])*\||[^|}])*\}/;
const syntaxOrLetter = new RegExp(`(${syntax.source})|[a-z]`, "gis");

function changeText(text: string): string {
  return text.replace(syntaxOrLetter, (found: string, kept?: string) => {
    if (kept) return kept;
    const letter = accented[plain.indexOf(found)] ?? found;
    // Double vowels make the text longer.
    return /[aeiou]/i.test(found) ? letter + letter.toLowerCase() : letter;
  });
}

function changeTexts<T extends Messages | Record<string, string>>(messages: T): T {
  const changed = Object.entries(messages).map(([name, message]) => {
    if (name === "$schema") return [name, message];
    if (typeof message === "string") return [name, changeText(message)];
    if (Array.isArray(message)) {
      return [name, message.map((item) => ({ ...item, match: changeTexts(item.match) }))];
    }
    return [name, changeTexts(message)];
  });
  return Object.fromEntries(changed) as T;
}

/** The same messages with accents and more length. Only the texts change, not their syntax. */
export function makeTestLanguage(english: Messages): Messages {
  return changeTexts(english);
}

if (import.meta.main) {
  const directory = join(import.meta.dirname, "../apps/web/messages");
  const english = JSON.parse(readFileSync(join(directory, "en.json"), "utf8")) as Messages;
  const file = `${JSON.stringify(makeTestLanguage(english), null, 2)}\n`;
  writeFileSync(join(directory, "en-XA.json"), file);
}
