# Contract: Pages and Emails

This adds to [the pages, cookie, headers and emails of 002](../../002-accounts/contracts/web.md), whose rules apply to every new page.

## Pages

| Address | Shows | After success |
|---|---|---|
| `/account` | As before, with links to the three pages below. With `?done=name` or `?done=password`, a message that it worked. | |
| `/account/display-name` | The display name, filled in with the current one | `/account?done=name` |
| `/account/password` | The current password and a new one | `/account?done=password` |
| `/account/delete` | What is removed, what is kept, that it cannot be undone, and the current password | `/account-deleted` |
| `/account-deleted` | That the account is deleted and an email follows. Public, and the same for everyone who opens it. | |

- The three pages are private. Without a valid session, opening or sending one leads to `/log-in?next=` with its own address. `/log-in` shows its message "Log in to see your account" for `/account` and every address below it.
- Every form is sent by `POST`, so that a password or another secret never ends up in an address, also when a form is sent before the page's scripts have loaded.
- A failed form keeps the display name and never a password.
- A wrong current password is shown at its field.
- `login_locked` is a message above the form with a link to `/forgot-password`. The player stays logged in.
- When the web app cannot reach the API or the API fails, the message above the form asks to try again. If the answer was only lost, a second try of the deletion leads to the login page.
- The web server passes a display name on without checking it, so that every submitted change counts towards the limit. The browser may check it before sending.

Two things are accepted, because nothing is changed or lost by them:

- The message on `/account` depends only on `done` in the address, like `/log-in?done=reset`. A link on another website, or a reload, can show it although nothing was changed.
- Before the page's scripts have loaded, a second click on the button can end on `/log-in`, although the first one has deleted the account or changed the password. The email says what happened.

## Session cookie

- A password change sends a new cookie with the same lifetime as before: until the browser closes, or 400 days with "Stay logged in". The key in the old cookie stops working.
- A deletion removes the cookie.
- The web server passes both on, as for login and logout.

## Emails

Both have no limit and count towards none.

| Email | When | Says |
|---|---|---|
| Your password was changed | After a reset, and now after a change | That other devices were logged out, and if it was not the player: set a new password, with a link to `/forgot-password` |
| Your account was deleted | After a deletion | That the account is gone, and if it was not the player: write to the support address. No link and no display name. |

The text of the first one said "logged out on all your devices". It gets a wording that is true after a reset and after a change.

## Privacy policy

`/privacy` says, with a new version in `legal.ts` and `LegalVersions.cs`:

- how a player deletes the account, and what is removed at once
- that security records with IP addresses stay until their 90 days end, without the account
- that the limits of emails to an address stay for about an hour
- that the ID and deletion time of the account are kept for 30 days, and why
- that backups may hold the data for up to 30 days
- that an entered current password counts like a login

The sentences that a player cannot delete the account, and that support does it, are removed. The terms of use do not change.
