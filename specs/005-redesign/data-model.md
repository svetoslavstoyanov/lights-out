# Data Model: Redesign

Nothing stored changes, and there is no migration.

## Session (read only)

The new check uses the existing row. A session is open when its key has the right form, its row exists and `LastActivityAt` is younger than 24 hours, or 14 days with "Stay logged in". The check writes nothing.

## Header state (in the browser, not stored)

| Value | Header shows |
|---|---|
| unknown (first page, or the check failed) | neither link, the room stays |
| logged in | "Account" |
| logged out | "Log in" |

```mermaid
stateDiagram-v2
  [*] --> Unknown
  Unknown --> LoggedIn: answer true
  Unknown --> LoggedOut: answer false
  LoggedIn --> LoggedOut: answer false, logout or deletion
  LoggedOut --> LoggedIn: answer true or login
  LoggedIn --> Unknown: check failed
  LoggedOut --> Unknown: check failed
```
