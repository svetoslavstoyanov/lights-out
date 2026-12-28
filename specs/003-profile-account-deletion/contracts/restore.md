# Contract: Backups and Deleted Accounts

What the deployment spec must do, so that a deleted account stays deleted (FR-007). This feature delivers the table `DeletedAccounts`, its cleanup and a test of the statement below. It sets up no backups.

## Backups

- No backup is older than 30 days. This also holds for copies at other places.
- A database backup leaves out the rows of `DeletedAccounts`, for example with `pg_dump --exclude-table-data='"DeletedAccounts"'`.
- The rows are copied on their own to a place that survives the loss of the database. A deletion after the newest copy is forgotten if the database is lost, so the copies must be much more frequent than the backups. The deployment spec sets the time.
- A copy keeps no row longer than 30 days after its `DeletedAt`.

## Restore

1. Stop the API, so that no player can use the game.
2. If the old database can still be read, copy its rows of `DeletedAccounts`. Otherwise, use the newest copy.
3. Restore the backup and apply the database changes.
4. Put the rows into `DeletedAccounts`.
5. Run the statement:

   ```sql
   DELETE FROM "Accounts" WHERE "Id" IN (SELECT "AccountId" FROM "DeletedAccounts");
   ```

6. Start the API.

- The foreign keys delete sessions, email links and reserved names with the accounts, and unlink their security records.
- Old rows of `LoginAttempts` have only a hash of an address. The cleanup deletes them when the API starts.
- An account that was created after the backup is not in it, so its ID in the list deletes nothing.
