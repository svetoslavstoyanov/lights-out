import { expect, it } from "vite-plus/test";
import { describeError } from "./errors.ts";

it("describes an error and its causes by name and place in the code, without messages", () => {
  const cause = new TypeError("hidden7f3a\n    at hidden7f3a");
  const [error, reason, ...others] = describeError(new Error("hidden7f3a", { cause }));

  expect(error.name).toBe("Error");
  expect(reason.name).toBe("TypeError");
  expect(others).toEqual([]);
  for (const { stack } of [error, reason]) {
    expect(stack[0]).toMatch(/^at .*errors\.test\.ts:\d+:\d+\)?$/);
    expect(stack.join()).not.toContain("hidden7f3a");
  }
});

it.each(["hidden7f3a", undefined, null, { token: "hidden7f3a" }])(
  "describes %j, which is thrown but not an error, only by its type",
  (thrown) => {
    expect(describeError(thrown)).toEqual([{ name: typeof thrown, stack: [] }]);
  },
);

it("ends when an error is its own cause", () => {
  const error = new Error("failed");
  error.cause = error;

  expect(describeError(error).length).toBeLessThanOrEqual(5);
});
