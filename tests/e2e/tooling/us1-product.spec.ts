import { execFileSync } from "node:child_process";
import { existsSync, readFileSync } from "node:fs";
import { join } from "node:path";
import { expect } from "@playwright/test";
import { withApp } from "../support/app.ts";
import { repositoryRoot } from "../support/commands.ts";
import { changeSetting, readSetting } from "../support/instance.ts";
import { test } from "../support/prepared.ts";

test("FR-007 a changed PRODUCT_NAME appears on the base page", async ({ prepared, page }) => {
  test.setTimeout(15 * 60_000);
  const restore = changeSetting(join(prepared.path, ".env"), "PRODUCT_NAME", "Qa Grid 7f3a");

  try {
    await withApp(prepared.path, async (app) => {
      await page.goto(`${app.url}/`);

      await expect(page.locator("body")).toContainText("Qa Grid 7f3a");
      await expect(page.locator("body")).not.toContainText("Lights Out");
    });
  } finally {
    restore();
  }
});

test("FR-007 no file in apps/ or packages/ contains the product name, domain or address", () => {
  const example = join(repositoryRoot, ".env.example");
  const address = readSetting(example, "SUPPORT_EMAIL");
  expect(readSetting(example, "PRODUCT_NAME"), "PRODUCT_NAME in .env.example").toBeTruthy();
  expect(address, "SUPPORT_EMAIL in .env.example").toBeTruthy();
  const forbidden = ["Lights Out", "lights-out.party", address!].map((text) => text.toLowerCase());

  // Every committed or new file, so also the committed generated ones.
  const files = execFileSync(
    "git",
    ["ls-files", "--cached", "--others", "--exclude-standard", "-z", "--", "apps", "packages"],
    { cwd: repositoryRoot, encoding: "utf8" },
  )
    .split("\0")
    .filter((file) => file && existsSync(join(repositoryRoot, file)));
  expect(files.length).toBeGreaterThan(0);

  const found = files.flatMap((file) => {
    const content = readFileSync(join(repositoryRoot, file), "utf8").toLowerCase();
    return forbidden.filter((text) => content.includes(text)).map((text) => `${file}: ${text}`);
  });
  expect(found).toEqual([]);
});
