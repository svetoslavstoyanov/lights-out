# Data Model: Accounts

All times are in UTC. "Hash" means SHA-256 of a random key or of a normalised email address, except for passwords, which use Argon2id.

```mermaid
erDiagram
  Account ||--o{ Session : has
  Account ||--o{ EmailLink : has
  Account |o--o{ SecurityRecord : "may have"
  Account {
    uuid id PK
    text displayName UK
    text email UK
    text passwordHash
    text language
    boolean emailConfirmed
    timestamp signedUpAt
    timestamp termsAcceptedAt
    text termsVersion
    text privacyVersion
  }
  Session {
    bytes keyHash PK
    uuid accountId FK
    boolean stayLoggedIn
    timestamp startedAt
    timestamp lastActivityAt
  }
  EmailLink {
    uuid id PK
    uuid accountId FK
    text purpose
    bytes tokenHash UK
    timestamp createdAt
    timestamp expiresAt
    timestamp usedAt
    timestamp replacedAt
  }
  LoginAttempts {
    bytes emailHash PK
    timestamps attempts
    timestamp lockedUntil
  }
  SecurityRecord {
    bigint id PK
    text type
    timestamp at
    inet ipAddress
    uuid accountId FK
  }
```

The tables are `Accounts`, `Sessions`, `EmailLinks`, `LoginAttempts` and `SecurityRecords`. Their columns have the names above with a capital first letter, except `UserName` for `displayName`. Unique values that ignore case are compared in Identity's columns `NormalizedUserName` and `NormalizedEmail`.

## Account

| Field | Rules |
|---|---|
| `displayName` | 3 to 20 characters: A-Z, a-z, 0-9, and single `-` or `_` between them. Unique, ignoring case. Identity's `UserName`. |
| `email` | At most 254 characters. Spaces around it are removed. Unique, ignoring case. |
| `passwordHash` | From a password of 12 to 128 characters, only printable ASCII including the space (`^[ -~]+$`), that is not on the list of common passwords, ignoring case |
| `language` | A language of the message files, from the page used to sign up. Otherwise `en`. |
| `signedUpAt` | Set again when someone signs up again with an unconfirmed address. All other fields from the form are replaced then too, also the language and the upper and lower case of the address. |
| `termsAcceptedAt`, `termsVersion`, `privacyVersion` | Always present. The versions are dates such as `2026-12-25` and must be the current ones. |

- The confirmation of the minimum age is required for sign-up. It is not stored separately, because no account exists without it.
- Identity adds its own columns and three empty tables, for claims, tokens and outside logins. Nothing uses them yet.

### Reserved name

Table `ReservedNames`: `accountId` (primary key, a confirmed account), `normalizedName` (unique), `reservedAt`.

- Signing up with the address of a confirmed account writes this row instead of changing the account, or replaces the one it has. So an address has at most one, and its older name becomes free.
- A name is `taken` when another account has it, or when it is reserved through another address. The reserved name of the same address is accepted again, as for an unconfirmed account.
- The email address of a reservation is not shown anywhere, and the reservation gives nobody a right to the name.
- Of several people who take one name at the same moment, only one succeeds, also when one of them only reserves it. An index over one table cannot see this, so sign-ups with the same name wait for each other in the database.

### States

"Locked" is not stored in the account. It is the state of the email address in `LoginAttempts`, so it works the same without an account.

```mermaid
stateDiagram-v2
  [*] --> Unconfirmed: Sign up
  Unconfirmed --> Unconfirmed: Sign up again
  Unconfirmed --> Confirmed: Confirm with link and password
  Unconfirmed --> [*]: 7 days after the latest sign-up
```

## Session

- Valid while `lastActivityAt` is less than 24 hours old, or 14 days with `stayLoggedIn`.
- `lastActivityAt` is updated by requests that need a session, when it is more than one minute old.
- A successful login ends the session that the same browser had. A failed one leaves it.
- Logging out deletes one session. A password reset deletes all sessions of the account.

## Email link

`purpose` is `confirmEmail` (24 hours) or `resetPassword` (1 hour).

| State | When |
|---|---|
| `valid` | None of the others |
| `used` | `usedAt` is set |
| `replaced` | `replacedAt` is set, because the email with a newer link was handed over, or someone signed up again |
| `expired` | `expiresAt` has passed |
| `unknown` | No row has this token |

- The first matching row from `used` to `expired` counts.
- A wrong password on the confirmation page does not use the link.
- Using a link also marks the other open links of the account with the same purpose as used. Such a link exists while its email is on its way.
- Only confirmed accounts get a link with `resetPassword`.

## Login attempts

1. Remove attempts older than 15 minutes.
2. If `lockedUntil` is in the future, or 5 attempts are already there, refuse with `login_locked`.
3. Add this attempt and save, all in one transaction with the row locked.
4. Check the password.
5. If it is right, delete the row. If it was the fifth wrong one, set `lockedUntil` to 15 minutes from now and empty the list.

- A login with the right password for an unconfirmed account counts as a wrong one, so that the lock does not reveal the account. Confirming the address with the right password deletes the row.
- A refused attempt does not make the lock longer. It still counts towards the limit of its connection.
- An attempt that the limit of a connection refuses, or that has a wrong field such as a password of 129 characters, does not count towards the lock.
- Spaces around the address are removed, and upper and lower case do not matter, as at sign-up.
- Confirming an email address uses the same steps, and a password reset deletes the row.
- If the link stops working while the right password is checked, because another request used it, the answer is the code of the link and the row is still deleted. If a new sign-up replaced the password meanwhile, the attempt keeps counting.
- Whoever locks an account and its row here locks the account first.
- Logging out does not lock the account, but its record needs the account for a moment. A later feature that deletes confirmed accounts must handle a logout at the same moment, or the two could wait for each other.

## Security record

| Type | When |
|---|---|
| `signedUp` | An account was created or replaced |
| `emailConfirmed` | Through a link and the password |
| `loggedIn`, `loginFailed`, `loggedOut` | As named. `loginFailed` is also a wrong password while confirming, and a login with the right password for an unconfirmed account. |
| `loginLocked` | The lock started |
| `passwordReset` | A new password was set |
| `limitReached` | The first request refused by a limit for one connection, or the first email not sent because of a limit for one address. The same limit then adds no record for that connection or address until the length of its window has passed, so that a flood does not fill the table. |

- An attempt that is refused during a lock adds no record. `loginLocked` covers it.
- Each email job carries the visitor's IP address, so that a limit for one address can be recorded with it.
- `accountId` is empty for an unknown address, for a limit of one connection and after the account is deleted. A limit for one address has it when there is an account.
- `ipAddress` is the whole address, also for IPv6. The address that was typed is never stored.
- There is no page for these records. They are read directly in the database.

## Cleaning up

A background service runs at the start and then every hour. It deletes:

- unconfirmed accounts 7 days after `signedUpAt`, and reserved names 7 days after `reservedAt`, in the same run. Until this run, up to an hour later, they still count.
- security records after 90 days
- sessions that have ended. One that is being changed at that moment waits for the next run.
- links 7 days after they expired. One that is being changed at that moment waits for the next run.
- login attempts without a lock or a recent attempt
