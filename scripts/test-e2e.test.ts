import { expect, it } from "vite-plus/test";
import { needsApp } from "./test-e2e.ts";

const tooling =
  "  [tooling] › tooling/us1-mail.spec.ts:58:1 › the project [browser] is only a name\n";

it.each(["browser", "outage"])("starts the app for %s tests", (project) => {
  const list = `Listing tests:\n${tooling}  [${project}] › ${project}/a.spec.ts:1:1 › a page\n`;

  expect(needsApp(list)).toBe(true);
});

it("starts no app when only tooling tests are chosen, or none", () => {
  expect(needsApp(`Listing tests:\n${tooling}Total: 1 test in 1 file\n`)).toBe(false);
  expect(needsApp("Error: No tests found")).toBe(false);
});
