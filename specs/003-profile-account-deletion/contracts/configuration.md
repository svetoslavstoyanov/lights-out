# Contract: New Setting

This adds to [the settings of 001](../../001-project-setup/contracts/configuration.md), which is updated in the same pull request.

| Setting | Used by | Default | Meaning |
|---|---|---|---|
| `LIMIT_NAME_CHANGES` | API | 10 | Tries to change the display name of one account in one hour |

- It is optional and a whole number of at least 1, like the other limits. The browser tests always use the default.
- `LIMIT_LOGINS` now also counts the current password that a player enters to change the password or delete the account.
