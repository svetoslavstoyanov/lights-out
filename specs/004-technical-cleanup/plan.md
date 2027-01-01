# Implementation Plan: Technical Cleanup

**Branch**: `004-technical-cleanup` | **Date**: 2027-01-01 | **Spec**: [spec.md](spec.md)

## Summary

Make the checks fast and drop the no-JavaScript tests (story 1), move the API to controllers and feature folders without changing its behaviour (story 2), then trim the tests (story 3). Decisions and sources are in [research.md](research.md).

## Technical Context

- **Language**: C# on .NET 10, TypeScript (SvelteKit)
- **New dependencies**: FluentValidation 12.2.0 (request rules, Apache-2.0); TngTech.ArchUnitNET 0.13.5 with its xUnit v3 package (structure tests, Apache-2.0, tests only)
- **Storage**: PostgreSQL. No change and no migration ([data-model.md](data-model.md))
- **Testing**: xUnit v3, Vitest, Playwright
- **Performance goal**: pull request checks under 10 minutes
- **Constraints**: same behaviour, error codes, security records and limits
- **Scale**: about 4,000 lines of API code, 41,000 lines of tests

## Constitution Check

| Principle | Result |
|---|---|
| I. Spec first | Pass |
| II. Small, tested slices | **Changes**: acceptance tests for every scenario are no longer required |
| III. Clean boundaries | Pass, and stronger inside the API |
| V. Performance | Pass: the 10 minute limit is met again |
| VI. Server protects shared data | **Changes**: request rules are repeated by hand in the browser. The server's checks stay complete |
| VII. Language and accessibility | Pass: WCAG 2.2 AA stays, with one check per page |
| Technology: Zod generated for the API | **Changes**: lengths and formats are handwritten |
| Added abstraction needs a reason | Repositories and interfaces: the human asked for them, and they keep a later split possible |

The changes need the amendment in [contracts/constitution-amendment.md](contracts/constitution-amendment.md), which the human approves with this plan. It is the first task, so that the rest follows the new rules. Checked again after design: no other exception.

## Project Structure

```text
apps/api/src/LightsOut.Api/
  Features/
    Accounts/   Sessions/   Status/
      *Controller.cs
      Contracts/     interfaces and records that other features may use
      Services/      rules
      Repositories/  the only code that queries this feature's tables
      Requests/      request models and their validators
      Entities/
  Common/       Cleanup, Email, Errors, Logging, OpenApi, Passwords, Security, Settings, Validation
  Data/         AppDbContext, Migrations
  Program.cs
```

The rules for this structure are in [contracts/structure.md](contracts/structure.md). The checks are in [contracts/checks.md](contracts/checks.md).

## Design

**Controllers.** Each action keeps its address, operation name, answers and headers. Response descriptions move from the endpoint builder to attributes and one shared operation transformer.

**Validation.** One asynchronous action filter finds the `IValidator<T>` of each argument and answers with the same `validation_failed` shape. The order stays: read the body, validate, then count the connection limit. Account limits stay in their middleware, before validation.

**Points that can change behaviour by accident**, each covered by an existing API test or given one first:
- A body that cannot be read must still answer `bad_request`, not MVC's own answer.
- MVC must not add its own "required" errors.
- `ApiErrorWriter` finds JSON field names through minimal API metadata. It needs the controller's equivalent.
- JSON options (numbers are not read from text) must be set for MVC too.
- Public actions must stay public and private ones private.

**Published description.** Required fields, non-null types and the email format stay, through two small marker attributes, because the generated TypeScript types depend on them. Lengths and patterns leave it, and the web app's `rules.ts` files state them by hand.

**Transactions.** Services already share one database context per request. Repositories use it, so an action across features stays in one transaction, with the same lock order.

**Order.** Story 2 changes no acceptance test. Unit tests move with their code. Story 3 trims afterwards and writes `dropped-tests.md`.

## For the human

When the browser job is split, the GitHub ruleset "protect main and develop" must require `browser (1)` and `browser (2)` instead of `browser` (ADR 0003).
