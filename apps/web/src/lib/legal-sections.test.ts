import { readFileSync } from "node:fs";
import { join } from "node:path";
import { expect, it } from "vite-plus/test";
import { privacySections, termsSections } from "./legal-sections.ts";

const values = {
  productName: "Test Product",
  productDomain: "example.com",
  supportEmail: "support@example.com",
};

const english: Record<string, unknown> = JSON.parse(
  readFileSync(join(import.meta.dirname, "../../messages/en.json"), "utf8"),
);

const documents = [
  ["terms", termsSections],
  ["privacy", privacySections],
] as const;

const textsOf = (sections: typeof termsSections) =>
  sections.map(({ title, text }) => ({ title: title(values), text: text(values) }));

it.each(documents)("gives every section of the %s a title and a text", (_, sections) => {
  expect(sections.length).toBeGreaterThan(0);
  for (const { title, text } of textsOf(sections)) {
    expect(title.trim()).not.toBe("");
    expect(text.trim()).not.toBe("");
    expect(title + text).not.toMatch(/[{}]|undefined/);
  }
});

// A section that is missing in the list would silently not be on the page.
it.each(documents)("lists every section of the %s that has messages", (name, sections) => {
  const written = Object.keys(english).filter((key) =>
    new RegExp(`^${name}_.+_(title|text)$`).test(key),
  );
  const listed = sections.flatMap(({ title, text }) => [title.name, text.name]);

  expect(listed.toSorted()).toEqual(written.toSorted());
});

it.each(documents)("names the product, its domain and the support address in the %s", (_, list) => {
  const all = textsOf(list)
    .map(({ text }) => text)
    .join("\n");

  for (const value of Object.values(values)) expect(all).toContain(value);
});

it("says in the privacy policy that records with IP addresses are kept for 90 days", () => {
  const all = textsOf(privacySections)
    .map(({ text }) => text)
    .join("\n");

  expect(all).toContain("IP address");
  expect(all).toContain("90 days");
});
