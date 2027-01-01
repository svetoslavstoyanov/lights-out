# Structure Rules

Automatic tests in `LightsOut.Api.Tests` check rules 1 to 4.

1. A feature uses another only through its `Contracts` folder.
2. Only a feature's repositories use the database context and its entities. `Data` may name all entities. The one exception: `Common/Security` stores the security records, which every feature writes.
3. `Common` uses no feature.
4. Controllers use services, never repositories or the database.
5. Services and repositories have interfaces. Validators, requests and small helpers do not.

The login lock is a rule, so it lives in `Sessions`. `Accounts` uses it through `Sessions/Contracts`, and it locks an account row through `Accounts/Contracts`, in the same transaction.

Each feature deletes its own old data. One service in `Common/Cleanup` runs these through an interface in `Common`, in the same order and with the same transactions as today.

Reading the account number of the signed-in player is technical and goes to `Common`.

If other code in `Common` turns out to need a feature (email texts or security records may), it moves into that feature or takes the value from its caller.
