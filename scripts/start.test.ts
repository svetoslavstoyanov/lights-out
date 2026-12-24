import { expect, it } from "vite-plus/test";
import { findPortProblems } from "./start.ts";

const settings = { WEB_PORT: "5173", API_PORT: "5080", POSTGRES_PORT: "54320" };
const free = async () => true;

it("accepts free ports", async () => {
  expect(await findPortProblems(["WEB_PORT", "API_PORT"], settings, new Set(), free)).toEqual([]);
});

it("names every used port, its setting and the file to change", async () => {
  expect(
    await findPortProblems(["WEB_PORT", "API_PORT"], settings, new Set(), async () => false),
  ).toEqual([
    "Port 5173 is in use. Stop the program that has it, or change WEB_PORT in .instance.env.",
    "Port 5080 is in use. Stop the program that has it, or change API_PORT in .instance.env.",
  ]);
});

it("does not count a port that this checkout's own services have", async () => {
  const own = new Set([54320]);

  expect(await findPortProblems(["POSTGRES_PORT"], settings, own, async () => false)).toEqual([]);
});
