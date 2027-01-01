# Data Model

No table, column or migration changes. Only the owner is new:

| Owner | Tables |
|---|---|
| Accounts | `Accounts` and Identity's user tables, `ReservedNames`, `DeletedAccounts`, `EmailLinks` |
| Sessions | `Sessions`, `LoginAttempts` |
| Common/Security | `SecurityRecords` |

Foreign keys to `Accounts` with cascading deletes stay. They would need replacing only if a feature became its own service.
