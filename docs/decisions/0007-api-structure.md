# 0007: The API has feature folders with layers

**Date**: 2027-01-01 | **Status**: Accepted

## Context

The API had Minimal API endpoints that held the rules and the database queries together. Admin, game data and racing will add much more code. Each feature should be easy to find, look the same inside, and be able to become its own service later.

The comparison is in [research.md](../../specs/004-technical-cleanup/research.md) of 004.

## Decision

The API stays one application with one database. Each feature has a folder in `apps/api/src/LightsOut.Api/Features/`, with controllers, services, repositories, request models and entities. `Common/` holds technical code, and `Data/` the database context and the migrations.

1. A feature uses another only through its `Contracts` folder.
2. Only a feature's repositories use the database context and its entities. The security records in `Common/Security` are the one exception.
3. `Common` uses no feature.
4. Controllers use services, never repositories or the database.
5. Services and repositories have interfaces. Validators, requests and small helpers do not.

`StructureTests.cs` checks rules 1 to 4, also for code in a new folder beside these three. Rule 5 is checked in the review.

- **Transactions**: a service starts one through `ITransactions`. The repositories of all features share the database context of the request, so their changes are saved together or not at all.
- **Request rules**: FluentValidation validators, called by our own `ValidationFilter`. They give each broken rule its error code.
- **Rules in the browser**: `apps/web/src/lib/rules.ts` repeats lengths and patterns by hand. The published description no longer has them, and everything else in it still reaches the generated client.

## Reasons

- **Folders, not projects or services.** One application is simple to run, and an action across features can use one transaction. The tests keep the borders that separate projects would give.
- **Interfaces between features** show exactly what one needs from another. That list is the start of a later split.
- **Our own filter**, because FluentValidation no longer supports its automatic validation in ASP.NET Core and recommends calling the validators. The filter also keeps the order: read the body, check it, then count the limit of the connection. It checks only bodies, so a test refuses an action that takes another request model, such as one from the query. A single value from the address has no validator: its action checks it.
- **Rules by hand in the browser**, because copying validators into the description would need more code of our own. A later spec may fetch or generate them.

## Consequences

- A small feature has more files than before.
- The tests read compiled code, so a review must look for what they cannot see:
  - a table that is named only in SQL
  - a constant of another feature, because the compiler copies its value
  - an endpoint in a class that is no controller, because rule 4 looks only at controllers
  - `Program.cs`, which puts all features together and is left out
- The rules of the browser and the server can drift apart, and no test compares them. The server still checks everything. If the browser is less strict, the player sees the server's error after sending. If it is stricter, it refuses what the server would accept. Whoever changes a rule changes both.
- An interface in `Contracts` can depend on the caller's transaction and on a lock that it already holds. Its comment says so.

## If a feature becomes its own service

- Its `Contracts` interfaces become calls over the network, which can fail or be slow.
- It gets its own database. The foreign keys to `Accounts` and what they delete ([0006](./0006-account-deletion.md)) no longer work across the border.
- One transaction no longer covers both sides. Deleting an account, changing a password and the login lock need another way to complete fully or not at all.
- Code in `Common` that it needs becomes a package or a copy, and the security records need an owner.
