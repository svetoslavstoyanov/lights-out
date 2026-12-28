import { expect, test } from "../support/connection.ts";
import { appVersion, currentState, openStatus, refreshButton, value } from "../support/status.ts";

// The text styles of the page "Status page" in the Penpot file (plan.md, "Status page").
// They are the same on every board that shows the text: both widths and both colour modes.
test("US2 design: the status page has the font weights of the Penpot design", async ({ page }) => {
  await openStatus(page);
  const main = page.getByRole("main");
  const part = (name: string) => currentState(page).locator("dt").getByText(name, { exact: true });
  const state = (name: string) => value(currentState(page), name).getByText("Working");

  const styles = [
    ["title", main.getByRole("heading", { level: 1 }), "700"],
    ['heading "Current state"', main.getByRole("heading", { level: 2 }), "600"],
    ['name of the part "API"', part("API"), "600"],
    ['name of the part "Database"', part("Database"), "600"],
    ["state of the API", state("API"), "600"],
    ["state of the database", state("Database"), "600"],
    ["version", value(main, "Version").getByText(appVersion()), "500"],
    ["time of the last check", value(main, "Last checked").locator("time"), "500"],
    ["refresh button", refreshButton(page), "600"],
  ] as const;

  for (const [what, element, weight] of styles) {
    await expect.soft(element, `font weight of the ${what}`).toHaveCSS("font-weight", weight, {
      timeout: 500,
    });
  }
});
