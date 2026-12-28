# Quickstart: Accounts

How to see that the feature works. Details are in [contracts/web.md](./contracts/web.md) and [data-model.md](./data-model.md).

## Start

```bash
node scripts/setup.ts   # once, and after new packages
vp run start            # also applies the database changes
```

It prints the addresses of the web app and of the mail page, which shows every email that the app sends.

## Try it by hand

| Step | What you should see |
|---|---|
| 1. Open `/account` | The login page |
| 2. Go to `/sign-up` and submit it empty | A message next to each field |
| 3. Sign up with a new address | "An email is on its way", and the email on the mail page |
| 4. Log in before confirming | That the details are wrong or the address is not confirmed yet, with a way to get a new link |
| 5. Open the link from the newest email, type a wrong password, then the right one | An error first, then the login page |
| 6. Open the same link again | That it was already used |
| 7. Log in, starting from `/account` | The account page with your name and email address |
| 8. Open `/account` in a second tab, log out in the first, reload the second | The login page |
| 9. Log in with a wrong password 5 times, then with the right one | The same message about waiting or resetting. An address without an account behaves the same. |
| 10. Reset the password through `/forgot-password` | The lock is gone, the new password works, and an email says that it changed |
| 11. Sign up again with your confirmed address and a new display name | The same page as in step 3, and an email that you already have an account |

One address gets at most 3 emails in an hour after sign-ups, 3 after asking for a new confirmation link and 3 after asking for a reset. If an email does not arrive after several tries, use another address, or set higher limits in `.env` with the names in [contracts/configuration.md](./contracts/configuration.md). Then stop `vp run start` with Ctrl+C and start it again.

## Check the headers

```bash
curl -sI http://localhost:5173/log-in
curl -sI http://localhost:5173/no-such-page
```

Use the port from `.instance.env`. Both answers have the headers from [contracts/web.md](./contracts/web.md#headers-of-every-page), without `Strict-Transport-Security`, because the local app does not use HTTPS. The development app of `vp run start` also has `'unsafe-inline'` in `style-src`. The built app does not, and the browser tests check that.

## Run the tests

```bash
vp run test:api               # API, with a real database
vp run test:e2e browser       # pages, accessibility and headers
vp run verify                 # everything, once at the end
```
