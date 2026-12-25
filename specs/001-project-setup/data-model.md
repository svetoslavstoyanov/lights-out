# Data Model: Project Setup

This feature stores no product data. The database holds only EF Core's migration history. The models below travel between the API and the web app. Their exact format is in [contracts/openapi.yaml](./contracts/openapi.yaml).

## Status report

| Field | Type | Rules |
|---|---|---|
| `api` | component state | Always `ok`, because an answer proves that the API works |
| `database` | component state | `ok` if a simple query answers within 2 seconds, otherwise `unavailable` |
| `version` | text | The app version, never empty |
| `checkedAt` | date and time | UTC, set by the server when the check ends |

**Component state** is `ok` or `unavailable`. The report never includes the reason for a failure, server names or connection details. Those go to the log.

## API error

| Field | Type | Rules |
|---|---|---|
| `status` | number | Same as the HTTP status |
| `code` | text | A stable code from [contracts/errors.md](./contracts/errors.md) |
| `traceId` | text | 32 hexadecimal characters, the same as in the logs |
| `errors` | field names with lists of codes | Only for `validation_failed` |

## What the status page shows

| State | When | API | Database | Message |
|---|---|---|---|---|
| Working | Report received, database `ok` | Working | Working | None |
| Database down | Report received, database `unavailable` | Working | Unavailable | The database cannot be reached |
| Service unavailable | No answer in 3 seconds, or an error answer | Unavailable | Unknown | The service is unavailable |

- The page itself always answers 200 and shows the app version. In the last state, the version comes from the web app.
- States use text and an icon, not only colour.
- The refresh control is a normal button. The result of each refresh is announced to screen readers, also when nothing changed.

```mermaid
stateDiagram-v2
  [*] --> Working: Report, database ok
  [*] --> DatabaseDown: Report, database unavailable
  [*] --> ServiceUnavailable: No usable answer
  Working --> DatabaseDown: Refresh
  Working --> ServiceUnavailable: Refresh
  DatabaseDown --> Working: Refresh
  DatabaseDown --> ServiceUnavailable: Refresh
  ServiceUnavailable --> Working: Refresh
  ServiceUnavailable --> DatabaseDown: Refresh
```
