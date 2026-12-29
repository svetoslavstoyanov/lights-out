# Contract: Error Codes of Profile and Account Deletion

The format, codes and rules are those of [001](../../001-project-setup/contracts/errors.md) and [002](../../002-accounts/contracts/errors.md). There are no new codes. These get a wider meaning:

| Code | Status | Meaning here |
|---|---|---|
| `wrong_password` | 400 | The current password is wrong. Not 401, because the player is still logged in. |
| `login_locked` | 429 | Too many wrong passwords for the address of this account, here or at login, by anyone |
| `too_many_requests` | 429 | Too many password entries from this connection, or too many name changes of this account |
| `not_logged_in` | 401 | No valid session, also when the account was deleted a moment ago |

## Field codes

| Code | Fields |
|---|---|
| `required` | All. A `newPassword` of only spaces too. A current password of only spaces is checked like any other. |
| `too_short` | `displayName`, `newPassword` |
| `too_long` | `displayName`, `currentPassword`, `newPassword`, `password` |
| `invalid_characters` | `displayName`, `newPassword` |
| `too_common` | `newPassword` |
| `taken` | `displayName`. Another account has it, or it is reserved through another address. |

## Order of the checks

| Step | Name change | Password change and deletion |
|---|---|---|
| 1 | Session: `not_logged_in` | Session: `not_logged_in` |
| 2 | Limit of the account: `too_many_requests` | Fields: `validation_failed` |
| 3 | Fields: `validation_failed` | Limit of the connection: `too_many_requests` |
| 4 | `taken` | Lock of the address: `login_locked` |
| 5 | | Password: `wrong_password` |

- For a name change, every request that has a session takes a place in the limit, also with wrong fields. A refused request over the limit takes none. A body of another type than JSON is refused with 415 before all steps, and takes none either.
- For the other two, a request with a wrong field takes no place, checks no password and counts as no failed attempt, as at login.
- A current password that is too short or has other characters than allowed is only `wrong_password`.
- A new password that is the same as the current one is accepted.
- After any error, nothing has changed except the counters.
