import { expect, it } from "vite-plus/test";
import { findToolProblems } from "./tools.ts";

const installed: Record<string, string> = {
  "git --version": "git version 2.55.0",
  "pnpm --version": "12.0.0\n",
  "vp --version": "vp v1.11.1",
  "dotnet --list-sdks": "8.0.100 [/sdk]\n10.0.100 [/sdk]\n",
  "docker --version": "Docker version 29.10.2",
};
const answers = (changes: Record<string, string | undefined> = {}) => {
  const all = { ...installed, ...changes };
  return (command: string) => all[command];
};

it("accepts any release of the needed versions", () => {
  expect(findToolProblems("26.0.0", answers())).toEqual([]);
});

it("names an old Node with the version needed", () => {
  expect(findToolProblems("24.12.0", answers())).toEqual([
    "Node 26 is needed, but this is another version.",
  ]);
});

it.each([
  ["git --version", "git"],
  ["pnpm --version", "pnpm 12"],
  ["vp --version", "Vite+ (vp)"],
  ["dotnet --list-sdks", ".NET 10 SDK"],
  ["docker --version", "Docker"],
])("names the tool when `%s` does not work", (command, name) => {
  expect(findToolProblems("26.0.0", answers({ [command]: undefined }))).toEqual([
    `${name} is needed, but it was not found.`,
  ]);
});

it("names a wrong pnpm and .NET SDK together", () => {
  const read = answers({ "pnpm --version": "9.12.0\n", "dotnet --list-sdks": "8.0.100 [/10.0]\n" });

  expect(findToolProblems("26.0.0", read)).toEqual([
    "pnpm 12 is needed, but this is another version.",
    ".NET 10 SDK is needed, but this is another version.",
  ]);
});

it("names the .NET SDK when only its runtime is installed", () => {
  expect(findToolProblems("26.0.0", answers({ "dotnet --list-sdks": "" }))).toEqual([
    ".NET 10 SDK is needed, but it was not found.",
  ]);
});
