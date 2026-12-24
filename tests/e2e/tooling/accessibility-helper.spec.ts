import { expect, test } from "@playwright/test";
import {
  expectNoAccessibilityViolations,
  findAccessibilityViolations,
} from "../support/accessibility.ts";

// One problem for each WCAG version and level, to prove that its rules run.
const problems = [
  { rules: "WCAG 2.0 A", rule: "image-alt", html: `<img src="data:," width="40" height="40">` },
  {
    rules: "WCAG 2.0 AA",
    rule: "color-contrast",
    html: `<p style="color: #aaa; background: #fff">Hard to read</p>`,
  },
  {
    rules: "WCAG 2.1 AA",
    rule: "autocomplete-valid",
    html: `<label>Name <input autocomplete="nonsense"></label>`,
  },
  {
    rules: "WCAG 2.2 AA",
    rule: "target-size",
    html: ["A", "B"]
      .map((name) => `<button style="width:12px;height:12px;padding:0;margin:0">${name}</button>`)
      .join(""),
  },
];

const document = (body: string) => `<!doctype html>
  <html lang="en"><head><title>Example</title></head><body>${body}</body></html>`;

for (const { rules, rule, html } of problems) {
  test(`the accessibility check fails on a ${rules} problem`, async ({ page }) => {
    await page.setContent(document(html));

    const violations = await findAccessibilityViolations(page);

    expect(violations.map((violation) => violation.rule)).toEqual([rule]);
    await expect(expectNoAccessibilityViolations(page)).rejects.toThrow(rule);
  });
}

test("the accessibility check ignores advice that is not part of WCAG", async ({ page }) => {
  // Content outside a landmark and a page without a heading break only best practices.
  await page.setContent(document("<p>Text</p>"));

  await expectNoAccessibilityViolations(page);
});
