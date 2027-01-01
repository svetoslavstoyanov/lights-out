# Constitution Amendment: 1.3.1 to 2.0.0

Major, because two principles are redefined.

**Principle II**, replace the bullet that starts "Every feature has automated tests" with:
> - Every feature has automated tests. Each rule is tested once. API tests check what a caller of the API gets. Unit tests cover only logic that an API test cannot reach or would be slow to cover. Browser tests cover the main path and main error of each user story, and one accessibility check of each page. Edge cases may be left out and listed for later, except those about security, data protection or permissions. `tasks.md` MUST list test tasks before the implementation tasks they cover.

**Principle II**, replace the bullet that starts "Inside each slice" with:
> - Inside each slice, a test that fails comes first, at the level the rules above ask for, then the simplest code that makes it pass.

**Principle VI**, replace "Request rules are defined once, ..." with:
> - The server checks every request with its own rules. The browser may repeat them by hand to help the player, but never replaces the server's checks.

**Technology table**, "Validation":
> FluentValidation on the server. Zod in the browser: generated types and shapes, handwritten rules

**Technology table**, "Backend": add
> controllers, services and repositories in feature folders

The task template and the agent files are updated to match.
