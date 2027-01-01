# Checking the Feature

1. `vp run verify` passes.
2. Open a pull request with a product change: all checks finish in under 10 minutes.
3. Story 2: the API acceptance tests pass with no change to their files (`git diff develop -- apps/api/tests/LightsOut.Api.AcceptanceTests` shows only story 3's removals).
4. `vp run generate`: the client differs only where lengths and patterns are gone.
5. Break a rule of [contracts/structure.md](contracts/structure.md) on purpose: the API tests name it.
6. `git grep javaScriptEnabled tests` finds nothing.
