import { test } from "../support/connection.ts";
import { expectNoAccessibilityViolations } from "../support/accessibility.ts";

// An example for the page tests. It uses a page in memory, so no app has to run.
test("a page with a title, a language and a named button has no accessibility errors", async ({
  page,
}) => {
  await page.setContent(`<!doctype html>
    <html lang="en">
      <head><title>Example</title></head>
      <body><main><h1>Example</h1><button type="button">Refresh</button></main></body>
    </html>`);

  await expectNoAccessibilityViolations(page);
});
