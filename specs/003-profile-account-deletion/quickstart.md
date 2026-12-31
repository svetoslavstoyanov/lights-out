# Quickstart: Profile and Account Deletion

How to see that the feature works. Details are in [contracts/web.md](./contracts/web.md) and [data-model.md](./data-model.md).

## Start

```bash
node scripts/setup.ts   # once, and after new packages
vp run start            # also applies the database changes
```

It prints the addresses of the web app and of the mail page. You need a confirmed account: steps 3 to 7 in the [quickstart of 002](../002-accounts/quickstart.md#try-it-by-hand).

## Try it by hand

| Step | What you should see |
|---|---|
| 1. Log in and open `/account` | Your name and address, and links to change the name or password and to delete the account |
| 2. Change the display name to a new one | The account page with the new name and a message |
| 3. Change only its upper and lower case | It is accepted |
| 4. Submit the name of another account | That it is taken. What you typed stays. |
| 5. Log in with a second browser. In the first, change the password with a wrong current one, then with the right one | An error at the field first. Then the first browser stays logged in, and the second has to log in again. |
| 6. Look at the mail page | "Your password was changed", with what to do if it was not you |
| 7. Open `/account/delete` | What is removed, what is kept, and that it cannot be undone |
| 8. Enter a wrong password 5 times, then the right one | The message about too many attempts. `/account` still opens. |
| 9. Reset the password through the link, log in, open `/account/delete` in two tabs and confirm in the first | "Your account was deleted", and a last email |
| 10. Confirm in the second tab | The login page |
| 11. Sign up with the same address and display name | It works like a new sign-up |

An hour allows 10 tries to change the name. For more, set `LIMIT_NAME_CHANGES` in `.env` and start again.

## Look into the database

After step 9, the account is in none of the tables. `DeletedAccounts` has its ID and the time, and its rows in `SecurityRecords` have an empty `AccountId`.

## Run the tests

```bash
vp run test:api               # API, with a real database
vp run test:e2e browser       # pages, accessibility and headers
vp run verify                 # everything, once at the end
```
