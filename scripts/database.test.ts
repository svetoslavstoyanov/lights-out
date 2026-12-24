import { expect, it } from "vite-plus/test";
import { isYes, quoteIdentifier } from "./database.ts";

it.each(["y", "yes", " YES \n"])("takes %j as a yes", (answer) => {
  expect(isYes(answer)).toBe(true);
});

it.each(["", "n", "no", "yep", "y y"])("takes %j as a no", (answer) => {
  expect(isYes(answer)).toBe(false);
});

it("quotes a database name for SQL", () => {
  expect(quoteIdentifier('a"b')).toBe('"a""b"');
});
