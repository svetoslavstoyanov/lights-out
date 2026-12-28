# 0006: An account is deleted at once, in one transaction

**Date**: 2026-12-28 | **Status**: Accepted

## Context

A player can delete their account and personal data. A deletion must complete fully or change nothing, and the account must stay deleted after a restore from an older backup (FR-007). Security records stay for 90 days, but nothing except the IP address may link them to the player (FR-009).

The comparison is in [research.md](../../specs/003-profile-account-deletion/research.md), sections 3 to 6, and the tables are in [data-model.md](../../specs/003-profile-account-deletion/data-model.md).

## Decision

- **One transaction** deletes the account and the failed logins of its address, and adds a row to `DeletedAccounts` and a security record without the account.
- **Foreign keys do the rest.** They delete sessions, email links and the reserved name, and empty the account in its older security records.
- **The password is checked first**, by `CurrentPassword`, with nothing locked. The transaction then locks the account with `FOR UPDATE`, before any other row.
- **The final email** is queued after the commit. Its job holds only the address and the language, in memory.
- **`DeletedAccounts`** keeps the ID and the deletion time for 30 days. It is stored apart from the backups. After a restore, one SQL statement deletes these accounts again before the API starts. The steps are in [restore.md](../../specs/003-profile-account-deletion/contracts/restore.md).

## Reasons

- **Not a mark that is cleaned up later.** Personal data would stay after the deletion, and every query would have to know the mark.
- **Foreign keys instead of a list of tables in code.** Such a list can become incomplete. The same keys also work for the statement after a restore, which does not run our code.
- **The strongest lock at once.** A deletion needs `FOR UPDATE` in any case, and making a lock stronger later can end in a deadlock.
- **A table for the deleted accounts**, because only a row in the same transaction is there exactly when the account is gone. A file could name an account that still exists, or miss one. Another service could fail during a deletion.
- **A step of the restore, not of every start.** The API would otherwise hide it, and it must also start without a database.
- **Email in memory**, because a queue in the database would store the address of a deleted account.

## At the same moment

- Whoever locks the account first wins, and the other one then sees the result. The table in section 4 of research.md lists each case.
- If a password reset commits first, it wins: the deletion finds a changed hash, checks the password again and is refused, because the old password is now wrong. The player can log in with the new password and delete the account then.
- The hourly cleanup leaves security records that a deletion is changing for its next run.

## Consequences

- A deletion cannot be undone.
- A feature that stores player data must decide in its foreign key to `Accounts` what a deletion does with it.
- Work inside the transaction must not wait for a security record with its own connection. That record would wait for the lock of the account, and PostgreSQL would not see the deadlock.
- If the API stops before the final email is sent, the email is lost. The deletion still counts.
- If the database is lost, deletions after the newest copy of `DeletedAccounts` are lost too. The deployment spec must therefore copy it much more often than it makes backups, and keep no backup for more than 30 days. Until then, there are no backups and no copies.
- The test `AnAccountFromAnOlderBackupIsDeletedAgainAndNoOther` runs the statement on rows that it puts back itself. A restore of a real backup has to be tested with the deployment.
