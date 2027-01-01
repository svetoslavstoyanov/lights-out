# Structure Rules

Automatic tests in `LightsOut.Api.Tests` check rules 1 to 4.

1. A feature uses another only through its `Contracts` folder.
2. Only a feature's repositories use the database context and its entities. `Data` may name all entities.
3. `Common` uses no feature.
4. Controllers use services, never repositories or the database.
5. Services and repositories have interfaces. Validators, requests and small helpers do not.

If code in `Common` turns out to need a feature (email texts or security records may), it moves into that feature or takes the value from its caller.
