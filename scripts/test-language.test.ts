import { expect, it } from "vite-plus/test";
import { makeTestLanguage } from "./test-language.ts";

it("adds accents and length, and stays readable", () => {
  expect(makeTestLanguage({ title: "Service status" })).toEqual({ title: "Šééŕvííćéé šţááţúúš" });
});

it("keeps the names of nested messages", () => {
  expect(makeTestLanguage({ status: { api: { title: "Go" } } })).toEqual({
    status: { api: { title: "Ĝöö" } },
  });
});

it("keeps the schema address", () => {
  const $schema = "https://inlang.com/schema/inlang-message-format";
  expect(makeTestLanguage({ $schema, go: "Go" })).toEqual({ $schema, go: "Ĝöö" });
});

it("keeps placeholders, also with formatting options", () => {
  expect(makeTestLanguage({ a: "Go {name}, {rate: number style=percent} go" })).toEqual({
    a: "Ĝöö {name}, {rate: number style=percent} ĝöö",
  });
});

it("keeps markup, also with a closing brace inside a quoted option", () => {
  expect(makeTestLanguage({ a: "{#link to=|/a}b\\|c| rel=$rel}Go{/link}{#icon/} go" })).toEqual({
    a: "{#link to=|/a}b\\|c| rel=$rel}Ĝöö{/link}{#icon/} ĝöö",
  });
});

it("keeps escaped braces, and changes the text between them", () => {
  expect(makeTestLanguage({ a: "\\{go\\} \\\\{name}" })).toEqual({ a: "\\{ĝöö\\} \\\\{name}" });
});

it("changes only the texts of a message with variants", () => {
  const structure = {
    declarations: ["input count", "local countPlural = count: plural"],
    selectors: ["countPlural"],
  };
  expect(
    makeTestLanguage({
      laps: [
        { ...structure, match: { "countPlural=one": "{count} go", "countPlural=other": "Go" } },
      ],
    }),
  ).toEqual({
    laps: [
      { ...structure, match: { "countPlural=one": "{count} ĝöö", "countPlural=other": "Ĝöö" } },
    ],
  });
});
