import { expect, it } from "vite-plus/test";
import { isLoginRefused, isYes } from "./database.ts";

it.each(["y", "yes", " YES \n"])("takes %j as a yes", (answer) => {
  expect(isYes(answer)).toBe(true);
});

it.each(["", "n", "no", "yep", "y y"])("takes %j as a no", (answer) => {
  expect(isYes(answer)).toBe(false);
});

it("knows a refused login from other errors", () => {
  const start = 'psql: error: connection to server at "postgres" (172.18.0.2), port 5432 failed: ';

  expect(isLoginRefused(`${start}FATAL:  password authentication failed for user "name"\n`)).toBe(
    true,
  );
  expect(isLoginRefused(`${start}FATAL:  sorry, too many clients already\n`)).toBe(false);
  expect(isLoginRefused(`${start}Connection refused\n`)).toBe(false);
  expect(isLoginRefused("")).toBe(false);
});
