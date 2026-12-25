import { expect, it } from "vite-plus/test";
import { toDotnetArguments } from "./test-api.ts";

it("runs every API test without arguments", () => {
  expect(toDotnetArguments([])).toEqual([]);
});

it("turns --test into a filter on part of the test name", () => {
  expect(toDotnetArguments(["--test", "Status"])).toEqual(["--filter-method", "*Status*"]);
});

it("passes other arguments on unchanged", () => {
  expect(toDotnetArguments(["--no-build"])).toEqual(["--no-build"]);
});

it("refuses --test without a name", () => {
  expect(() => toDotnetArguments(["--test"])).toThrow("--test needs a test name");
});
