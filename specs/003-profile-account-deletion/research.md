# Research: Profile and Account Deletion

**Date**: 2026-12-28 | **Plan**: [plan.md](./plan.md)

No new package is needed. The libraries and versions are those of [002](../002-accounts/research.md). **To prove** marks a point that rests on reasoning or on our own code instead of documentation. The task that builds it proves it with a test.

## 1. Checking the current password

- **Decision**: One new class checks the password of a logged-in player, for the password change and the deletion. It uses the same steps as a login:
  1. Read the account of the session by its ID, for its address. Count the attempt with `LoginLock.TryStartAsync`, before the check.
  2. Read the account again and verify the password, with nothing locked in the database.
  3. If it is wrong, call `LoginLock.FailAsync`, which also writes the records.
  4. If it is right, open a transaction, lock the account and compare the stored hash with the one that was checked. If it changed meanwhile, start again at step 2.
  5. Remove the failed attempts and do the work, in the same transaction.
  - If the account is gone at any step after the attempt was counted, delete the row of the address in `LoginAttempts` and answer `not_logged_in`. Otherwise, a request at the same moment as a deletion would leave a new row behind.
- **Rationale**: The lock, the records and the clearing of attempts already exist and are tested. OWASP asks for the current password before sensitive changes, so that an open browser or a stolen session is not enough.
- **Alternatives considered**: A "recently confirmed" mark on the session would save typing, but adds a state that the spec does not ask for.
- **Sources**: [Authentication, OWASP](https://cheatsheetseries.owasp.org/cheatsheets/Authentication_Cheat_Sheet.html)

## 2. The session after a password change

- **Decision**: The change deletes all sessions of the account, including the current one, and starts a new one with the same "Stay logged in" choice. The answer has a new cookie. For the player, the session simply goes on.
- **Rationale**: OWASP names a password change as a moment to renew the session ID. Someone who has copied the key of this browser would otherwise stay logged in after the change that should lock them out.
- **Alternatives considered**: Keeping the row is simpler by a few lines, but leaves a copied key working.
- **Detail**: The change first looks for the current session, after locking the account. If it has ended meanwhile, the answer is `not_logged_in` and nothing changes, so that a logout at the same moment is not undone.
- **Detail**: If the answer is lost on its way, the password has changed and the browser has an old key. The player then logs in with the new password.
- **Sources**: [Session management, OWASP](https://cheatsheetseries.owasp.org/cheatsheets/Session_Management_Cheat_Sheet.html), "Renew the Session ID After Any Privilege Level Change"

## 3. Deleting in one step

- **Decision**: One transaction deletes the row in `Accounts` and the row in `LoginAttempts`, adds the row in `DeletedAccounts` and adds the security record. The foreign keys of 002 delete sessions, email links and the reserved name with the account, and empty `AccountId` in its security records.
- **Rationale**: A transaction completes fully or changes nothing, as FR-007 asks. No list of tables in code can become incomplete: a later feature that stores player data decides in its own foreign key what a deletion does.
- **Detail**: The endpoint does not stop when the browser hangs up.
- **Alternatives considered**: Marking the account as deleted and cleaning up later would keep personal data after the deletion, and every query would have to know the mark.
- **Sources**: [Constraints, PostgreSQL](https://www.postgresql.org/docs/18/ddl-constraints.html)

## 4. Requests at the same moment

- **Decision**: Deletion, name change and password change lock the account by its ID, with `FOR UPDATE`, before any other row. A name change takes the lock on the name before it (section 8). Logout locks it first too, with the weaker `FOR KEY SHARE`.
- **Rationale**:
  - PostgreSQL's documentation advises to take locks in the same order everywhere, and to take the strongest one that is needed first.
  - A `DELETE` takes `FOR UPDATE`, and so does a change of a column with a unique index, which the display name has. The existing `LockAccountAsync` takes `FOR NO KEY UPDATE`, which would have to become stronger later in the transaction.
  - Logout now deletes the session first, and its record then needs the account. A deletion does it the other way round, so the two would wait for each other. 002 left this to us ([data model](../002-accounts/data-model.md#login-attempts)).
- **What the others do**:

| At the same moment | Result |
|---|---|
| Login | It locks the account before it starts a session. If the deletion was first, it finds no account and fails as for an unknown address. |
| Password reset | It locks the account before it uses the link. If the deletion was first, the link is unknown. If the reset was first, the deletion checks the password again. |
| Logout | It waits for the deletion, finds no session and succeeds. |
| Sign-up with the same address | It waits for the deletion and then creates a new account. |
| An email with a reset link on its way | The link is deleted with the account, so it arrives and does not work. |
| Hourly cleanup of security records | See below. |

- **Change in the cleanup**: A deletion changes several security records, and the cleanup deletes several, perhaps in another order. The cleanup therefore skips records that are locked and takes them in its next run, as it already does for sessions and links.
- **To prove**: Tests hold one side open while the other runs, as the tests of 002 do.
- **Sources**: [Explicit locking, PostgreSQL](https://www.postgresql.org/docs/18/explicit-locking.html), sections 13.3.2 and 13.3.4

## 5. The list of deleted accounts

- **Decision**: A table `DeletedAccounts` with the account ID and the deletion time, written in the transaction of the deletion. The hourly cleanup deletes rows after 30 days. How it stays apart from the backups, and how it is used, is the contract for the deployment spec: [contracts/restore.md](./contracts/restore.md).
- **Rationale**: Only a row in the same transaction is there exactly when the account is gone. The table can be left out of a dump with `--exclude-table-data` and copied on its own. After a restore, one SQL statement deletes the accounts again, because the foreign keys do the rest.
- **Alternatives considered**:
  - A file written by the API. Written before the commit, it can name an account that was not deleted, and a restore would then delete it. Written after it, a crash can lose an entry.
  - Object storage or a second database: another service that can fail during a deletion.
  - Deleting again each time the API starts: it hides a step of the restore in the normal start, and the API must also start without a database.
- **Limit**: The table is in the same database until it is copied. If the whole disk is lost, deletions after the newest copy are lost too. The contract therefore asks for frequent copies.
- **Sources**: [pg_dump](https://www.postgresql.org/docs/18/app-pgdump.html)

## 6. The final email

- **Decision**: The email job keeps the address and the language in memory, because there is no account to look up any more. It is added after the commit and tried three times within about a minute, like all emails. `EmailSender` gets an address and a language instead of a whole `Account`, so that the job does not hold the password hash.
- **Rationale**: The address is gone with the job, at the latest about a minute after its first try. A queue in the database would store the address of a deleted account.
- **Limit**: A crash of the API loses the email, as in 002. The page has already said that the account is deleted.
- **Related change**: The notice of a changed password finds its account by ID instead of address. Otherwise, a notice that waits for its next try could reach a new account with the same address, after a deletion and a new sign-up.

## 7. Limit for display name changes

- **Decision**: The counter of 002 (`Limit`) with the account ID as key: 10 in one hour, setting `LIMIT_NAME_CHANGES`. A small middleware after the session check counts the request, before .NET checks its fields.
- **Rationale**: FR-011 counts every submitted change, also one that is refused. The filter of 002 for connections runs after .NET's check of the request model, so names that break a rule would not count.
- **Detail**: The web server does not check the name itself but passes it on, so that a form without JavaScript counts too. A check in the browser that stops the sending is no submitted change.
- **Alternatives considered**: `DisableValidation()` on the endpoint and a check by hand would also work, but then this one endpoint would make its errors in another way.
- **To prove**: A test sends 10 invalid names and gets 429 for the next valid one.
- **Sources**: [Middleware order](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/middleware/?view=aspnetcore-10.0), [Validation in minimal APIs](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/minimal-apis?view=aspnetcore-10.0)

## 8. Unique display names

- **Decision**: A name change takes the same lock on the name as a sign-up (`pg_advisory_xact_lock`), then the lock on the account, then checks both tables with the query of the sign-up. Both move out of `SignUps` into a class that the two share.
- **Rationale**: Names are in two tables, `Accounts` and `ReservedNames`, so no single index can protect them. Sign-ups also take the name first, so nobody waits in a circle.
- **Detail**: If the player takes the name that is reserved through their own address, the reservation is deleted. It would otherwise hold the name for up to 7 days after they change it again, although FR-004 frees it at once.

## 9. Endpoints

- **Decision**: Three `POST` endpoints named after what happens: `/display-name-changes`, `/password-changes` and `/account-deletions`, like `/password-resets` in 002. None takes an account ID.
- **Rationale**: The deletion needs a password in its body. HTTP gives the content of a `DELETE` no meaning, and some servers refuse it. Without an ID in the request, no request can name another player's account.
- **Alternatives considered**: `DELETE /account` with the password in a header would put a secret where proxies may log it.
- **Sources**: [RFC 9110, section 9.3.5](https://www.rfc-editor.org/rfc/rfc9110.html#section-9.3.5)

## 10. Pages

- **Decision**: One page for each task under `/account`, with links from the account page. Each has one form with a default action, like all forms of 002. The page after a deletion, `/account-deleted`, is public.
- **Rationale**: `createActionForm` holds one form for each page: its title, its message and the focus after a failed try. Separate pages reuse it unchanged, also without JavaScript.
- **Alternatives considered**: All forms on `/account` with named actions. A page with a default action cannot have named ones too, so logging out would change as well, and each error would have to find its form.
- **Sources**: [Form actions](https://svelte.dev/docs/kit/form-actions)

## 11. Requests from other websites

- **Decision**: Nothing new. SvelteKit refuses forms sent from another origin, the session cookie is `SameSite=Lax`, and the API reads only JSON.
- **Detail**: SvelteKit skips the check during development, so the tests for SC-003 run against the production build.
- **Sources**: [SvelteKit configuration, `csrf`](https://svelte.dev/docs/kit/configuration#csrf)
