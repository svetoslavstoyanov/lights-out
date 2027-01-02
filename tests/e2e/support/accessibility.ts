import AxeBuilder from "@axe-core/playwright";
import { expect, type Page } from "@playwright/test";

// Every level A and AA rule set of WCAG 2.0, 2.1 and 2.2 (the target of this project).
const WCAG_TAGS = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa", "wcag22a", "wcag22aa"];

export interface AccessibilityViolation {
  rule: string;
  help: string;
  elements: string[];
}

/** Checks the page as it looks now, so set the colour mode and state first. */
export async function findAccessibilityViolations(page: Page): Promise<AccessibilityViolation[]> {
  const { violations } = await new AxeBuilder({ page }).withTags(WCAG_TAGS).analyze();
  return violations.map(({ id, help, nodes }) => ({
    rule: id,
    help,
    elements: nodes.map((node) => node.target.join(" ")),
  }));
}

export async function expectNoAccessibilityViolations(page: Page, where = ""): Promise<void> {
  const message = `accessibility violations${where && ` ${where}`}`;
  expect(await findAccessibilityViolations(page), message).toEqual([]);
}
