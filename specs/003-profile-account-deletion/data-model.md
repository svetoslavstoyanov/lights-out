# Data Model: Profile and Account Deletion

This adds to the [data model of 002](../002-accounts/data-model.md). Everything that is not named here stays the same. All times are in UTC.

There is one new table, `DeletedAccounts`, and one migration for it. The new types of security records are text values and need no migration.

## What a deletion does

```mermaid
flowchart LR
  D[Deletion] -->|deletes| A[Accounts]
  A -->|cascade| S[Sessions]
  A -->|cascade| L[EmailLinks]
  A -->|cascade| N[ReservedNames]
  A -->|empties AccountId| R[SecurityRecords]
  D -->|deletes the row of the address| T[LoginAttempts]
  D -->|adds a row| X[DeletedAccounts]
  D -->|adds accountDeleted without an account| R
```

All of it is one transaction. The final email is added to the queue after it.

| Data | After a deletion |
|---|---|
| Email address, display name, password hash, language, accepted terms | Gone |
| Sessions, email links, the name reserved through the address | Gone |
| Failed logins and a lock of the address | Gone |
| Emails of the account that wait in memory | Keep the address until they are done, usually within a minute (FR-007). They find no account and send nothing. One that looks up the address may find a new account, if someone signed up with it again meanwhile. |
| The final email | In memory with its address and language until it is sent or its last try has failed |
| Email limits of the address, in memory | Stay for one hour after the last email or refusal that counted, and up to a minute more until the next cleanup of the limits (FR-008) |
| The account ID in the limit of name changes, in memory | Stays for one hour after the last try, and up to a minute more until the next cleanup of the limits |
| Security records | Stay until their 90 days end, without the account |
| Account ID and deletion time | In `DeletedAccounts` for 30 days |

## Deleted account

Table `DeletedAccounts`

| Field | Rules |
|---|---|
| `accountId` | uuid, primary key. No foreign key, because the account does not exist. |
| `deletedAt` | The time of the deletion |

- Nothing in the app shows or reads this table, except the cleanup. It is for a restore: [contracts/restore.md](./contracts/restore.md).
- Its rows are kept apart from the database backups. The deployment spec does this.

## Account

```mermaid
stateDiagram-v2
  [*] --> Unconfirmed: Sign up
  Unconfirmed --> Confirmed: Confirm
  Unconfirmed --> [*]: 7 days
  Confirmed --> Confirmed: Change display name or password
  Confirmed --> [*]: Delete
```

### Display name

- The rules are those of the sign-up, and the current name is accepted with another upper and lower case.
- A name is `taken` when another account has it, or when it is reserved through another address.
- If the new name is the one reserved through the player's own address, the reservation is deleted.
- The current name, unchanged in every letter, is accepted. Nothing is saved or recorded, but the attempt counts.

### Password

A change does this in one transaction:

1. Sets the new hash.
2. Deletes all sessions, and adds a new one for this browser with the same `stayLoggedIn`.
3. Marks the open links with `resetPassword` as used. The page of such a link then says that it was used, and offers to log in or to ask for a new one.
4. Deletes the login attempts of the address.
5. Adds the security record.

## Locks

- Name change, password change and deletion lock the row of the account, with `FOR UPDATE`, by the ID from the session. If it is gone, the answer is `not_logged_in`.
- It is the first lock they take, except in a name change, which locks the name and then the account, as a sign-up does.
- If the account is gone after an attempt was counted for its address, the row in `LoginAttempts` is deleted, so that nothing of the account stays behind.
- Logout locks the account with `FOR KEY SHARE` before it deletes its session. This replaces the last point under "Login attempts" of 002.
- Hashing and checking passwords happens before the locks.

## Security record

New types:

| Type | When |
|---|---|
| `displayNameChanged` | A name was changed. The record has neither name. |
| `passwordChanged` | A logged-in player set a new password. `passwordReset` stays for a link. |
| `accountDeleted` | An account was deleted. It never has an `accountId`. |

More causes for existing types:

- `loginFailed` and `loginLocked`: also for a wrong current password.
- `limitReached`: also for the limit of name changes, with the account.

## Cleaning up

The hourly run also deletes rows of `DeletedAccounts` 30 days after `deletedAt`. It now skips security records that someone changes at that moment, and takes them in the next run.
