import type { NavigationEvent } from "@sveltejs/kit";
import { afterEach, beforeEach, expect, it, vi } from "vite-plus/test";
import { handleError } from "./hooks.client.ts";

const mode = vi.hoisted(() => ({ dev: false }));
vi.mock("$app/env", () => mode);

let printed: unknown[][];
beforeEach(() => {
  mode.dev = false;
  printed = [];
  for (const method of ["log", "info", "warn", "error"] as const) {
    vi.spyOn(console, method).mockImplementation((...values) => void printed.push(values));
  }
});
afterEach(() => vi.restoreAllMocks());

const event = {} as NavigationEvent;

it.each([
  // Chrome, for data and for a part of the app
  "Failed to fetch",
  "Failed to fetch dynamically imported module: http://localhost/_app/immutable/nodes/2.js",
  "network error",
  // Firefox
  "NetworkError when attempting to fetch resource.",
  "error loading dynamically imported module: http://localhost/_app/immutable/nodes/2.js",
  "Error in input stream",
  // Safari
  "Load failed",
  "Load failed (localhost)",
  "The Internet connection appears to be offline.",
  "The network connection was lost.",
  "Importing a module script failed.",
])("marks a lost connection, which the browser describes as %j", (message) => {
  expect(handleError({ kind: "unknown", error: new TypeError(message), event })).toEqual({
    message: "Something went wrong",
    code: "service_unavailable",
  });
});

it.each([
  ["a mistake in the code", new TypeError("Cannot read properties of undefined (reading 'x')")],
  ["another kind of error with the same text", new Error("Failed to fetch")],
  ["something that is not an error", "Failed to fetch"],
])("does not call %s a lost connection", (_, error) => {
  expect(handleError({ kind: "unknown", error, event })).toEqual({
    message: "Something went wrong",
  });
});

it("passes on no text of an error of a page", () => {
  const error = { status: 403, message: "hidden7f3a" };
  expect(handleError({ kind: "app", error, event })).toEqual({ message: "Something went wrong" });
});

it("writes nothing in the browser's console, except during development", () => {
  const error = new TypeError("hidden7f3a");
  handleError({ kind: "unknown", error, event });
  expect(printed).toEqual([]);

  mode.dev = true;
  handleError({ kind: "unknown", error, event });
  expect(printed).toEqual([[error]]);
});
