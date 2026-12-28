# Implementation Plan: Profile and Account Deletion

**Branch**: `003-profile-account-deletion` | **Date**: 2026-12-28 | **Spec**: [spec.md](./spec.md)

## Summary

A logged-in player changes their display name or password, or deletes the account. Password change and deletion ask for the current password.

Three private endpoints and four pages are added to what 002 built. The deletion is one database transaction, and the existing foreign keys remove what belongs to the account. A new small table remembers deleted account IDs for 30 days, so that a restored backup cannot bring an account back. The reasons and sources are in [research.md](./research.md).

## Technical Context

**Language/Version**: TypeScript 6.0.3 on Node 26 LTS; C# on .NET 10 (LTS)

**Primary Dependencies**: Those of 002. Nothing new.

**Storage**: PostgreSQL 18. One new table, in [data-model.md](./data-model.md).

**Testing**: Vitest, xUnit v3 with Testcontainers, Playwright with axe

**Target Platform**: Current desktop browsers; pages also work at 320 px

**Project Type**: Web application in a monorepo

**Performance Goals**: The page limits in [docs/performance.md](../../docs/performance.md). The spec sets no times of its own.

**Constraints**: A deletion completes fully or changes nothing; forms work without JavaScript; no text for players in API code; WCAG 2.2 AA

**Scale/Scope**: Four new pages and one changed, three endpoints, one new email and one changed, one table, one setting

No open `NEEDS CLARIFICATION` items remain.

## Constitution Check

Checked before research and again after the design. No violations.

| Principle | Result | How the plan meets it |
|---|---|---|
| I. Spec First | Pass | The spec is clarified and approved. |
| II. Small, Tested Slices | Pass | Each user story is one slice. QA writes its tests from the spec and contracts first. |
| III. Clean Boundaries | Pass | The rules are in the API. Components only show state and collect input. |
| IV. A Simulation We Can Verify | Not applicable | No simulation yet. |
| V. Performance Is a Feature | Pass | The page size check covers the new pages. |
| VI. The Server Protects Shared Data | Pass | The endpoints are private by default and take the account only from the session. Rules are on the request models. |
| VII. Ready for Every Language and Player | Pass | All texts are in the message files. The final email uses the language of the account. |
| VIII. Our Own Identity | Pass | Texts take the product name and support address from the settings. |
| Technology and Structure | Pass | The existing stack. No new package, project or folder of the structure. |

## Project Structure

### Documentation (this feature)

```text
specs/003-profile-account-deletion/
├── spec.md
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/
│   ├── openapi.yaml       # endpoints
│   ├── errors.md          # codes and the order of checks
│   ├── web.md             # pages, cookie, emails and privacy policy
│   ├── configuration.md   # new setting
│   └── restore.md         # for the deployment spec
├── checklists/
└── tasks.md               # written by /speckit-tasks
```

### Source Code (repository root)

```text
apps/api/
├── src/LightsOut.Api/
│   ├── Accounts/          # current password check, name change, password change, deletion, shared name check
│   ├── Sessions/          # logout locks the account first; replacing a session
│   ├── Security/          # new record types, limit for each account
│   ├── Email/             # new email; sender takes an address and a language
│   ├── Cleanup/           # deleted accounts after 30 days; skips locked records
│   ├── Settings/          # LIMIT_NAME_CHANGES
│   └── Data/              # DeletedAccounts and its migration
└── tests/                 # as in 002
apps/web/
├── messages/en.json       # texts of pages and emails, privacy policy
└── src/
    ├── lib/server/        # loading the account or leading to the login page, for all private pages
    ├── lib/legal.ts       # new version of the privacy policy
    └── routes/
        ├── account/       # links and messages; display-name/, password/ and delete/ below it
        ├── account-deleted/
        └── log-in/        # its message for every address below /account
packages/api-client/       # generated again
scripts/settings.ts        # LIMIT_NAME_CHANGES, also in .env.example
tests/e2e/browser/         # acceptance tests
docs/decisions/            # 0006 account deletion and restores; 0004 gets the new key and the logout
```

**Structure Decision**: The structure of 002. New API code goes into the folders that exist.

## Design

### Deleting an account

```mermaid
sequenceDiagram
  participant B as Browser
  participant W as Web server
  participant A as API
  participant D as PostgreSQL
  participant Q as Email service
  B->>W: POST /account/delete (form)
  W->>W: Check that the form came from our own page
  W->>A: POST /api/v1/account-deletions (session cookie, password)
  A->>D: Find the session, count the attempt
  A->>A: Check the password
  alt Wrong password
    A->>D: Record it, perhaps start the lock
    A-->>W: 400 wrong_password
  else Right password
    A->>D: Lock the account. Has the password changed meanwhile?
    A->>D: Delete the account and its attempts, add to DeletedAccounts, add the record
    A->>Q: Final email, with the address in memory
    A-->>W: 204, remove the cookie
    W-->>B: /account-deleted
  end
```

### Rules for the API

- **Current password**: One class for password change and deletion, with the steps in [research.md](./research.md#1-checking-the-current-password). Both endpoints also have the limit for login attempts of the connection.
- **Same lock for everyone**: The three changes lock the account by ID, with `FOR UPDATE`. A name change locks the name first, then the account. A new method beside `LockAccountAsync` does this. Logout takes `FOR KEY SHARE` first. This must be done together with the deletion, not later.
- **Names**: The lock on a name and the check of both tables move from `SignUps` into a class that sign-up and name change share. The behaviour of the sign-up does not change.
- **Password rules**: `newPassword` has the same attributes as `password` in `SignUpRequest` and `ResetPasswordRequest`. A test compares the three in the OpenAPI document, so that they cannot drift apart.
- **New key after a password change**: `SessionStore` gets a way to replace all sessions of an account by one with the same choice. The endpoint writes the cookie.
- **Emails**: They are added only after the commit. The final email and the notice take no place in a limit.
- **Limit for each account**: Metadata on the endpoint and a small middleware after the session check, so that a name with a wrong form counts too.
- **Logs**: As in 002. A deletion adds no line of its own, and no line has an account ID.

### Rules for the web app

- One helper loads the account for all private pages. On `not_logged_in` it leads to the login page with the address of the page, and the form actions do the same.
- `passSessionOn` already passes on every session cookie of the API. The password change and the deletion use it unchanged.
- `/account-deleted` reads nothing and needs no session. It does not show who was deleted.
- `fieldMessages` gets the texts for `newPassword` and `currentPassword`. `error_wrong_password` stays the text of `/confirm-email`, and the new pages have their own.
- The page to change the password has the email address in a hidden field with `autocomplete="username"`, so that a password manager knows which entry to update.

### Design work

The designer makes the pages in the Penpot file `lights-out` during each story, as in 002: light mode at 1280 and 320 px, with all states and texts. The parts of 002 are enough: text field, password field, message, link, button and card. This plan gets the message tables when the designs are approved.

| Page | States to design |
|---|---|
| `/account` | Links to the three pages; after a changed name; after a changed password |
| `/account/display-name` | Form; field error; taken; over the limit; sending |
| `/account/password` | Form; wrong current password; field error; locked; over the limit; sending |
| `/account/delete` | What is removed and kept, with the form; wrong password; locked; over the limit; failed, nothing was deleted; sending |
| `/account-deleted` | The only state |

- The button that deletes must not look like the usual main button, and its text says what it does. Colour must not be the only difference. If no existing look fits, the designer adds one to `packages/ui` from the existing tokens.
- Deleting is one page with one form. There is no second question, because the password already prevents a click by mistake.

#### Pages of user story 1

The parts, tokens and forms are those of "Form parts" in [the plan of 002](../002-accounts/plan.md#form-parts). New is only one look of the button. The design is on the page **Account** of the Penpot file `lights-out`, in light mode. Only colours differ in dark mode. The boards:

| Boards | Shows |
|---|---|
| `delete account, light, 1280` and `320` | `/account/delete` |
| `delete account, … , light, 320`: empty password, wrong password, locked, over the limit, failed, sending | The form in this state, without the rest of the page |
| `button that deletes, states, light` | Normal, hover, pressed, focus, busy and disabled |
| `account deleted, light, 1280` and `320` | `/account-deleted` |
| `account with delete link, light, 1280` and `320` | `/account` |

**The button that deletes**

No existing look fits: `main` and `second` are the looks of harmless actions. T010 adds the look `destructive` to the button, from existing tokens.

| State | Look |
|---|---|
| Normal | `card` with a 2 px `destructive` border, the icon `trash-2` of 20 px and the text in `destructive`, 600. Same shape and size as the other buttons. |
| Hover, pressed | The background is `destructive` at 10% and at 20% |
| Focus, busy, disabled | As for every button |

It differs from the main button in more than colour: it is not filled, it has a thicker border and an icon, and its text says what it does. Contrast of the text and border (`destructive`):

| Behind it | Light | Dark |
|---|---|---|
| `card` | 7.5:1 | 10.4:1 |
| Pressed, on `background` (the weakest case) | 4.8:1 | 7.2:1 |

WCAG 2.2 AA asks for 4.5:1 for the text and 3:1 for the border.

**`/account/delete`**

One column of at most 448 px: the `h1`, the warning, a card, the form and the link back. There are 24 px between them. The warning is the message of kind `warning`, always shown. The card has two `h2`, each with a list, and the link to the privacy policy. The form has the error message when there is one, the password field and the button, which is as wide as its text, and below `sm` as the column.

| Message key | English text | Where |
|---|---|---|
| `delete_account_title` | Delete your account | `h1` |
| `delete_account_warning` | This deletes your account at once. You cannot undo it. | Message, kind `warning` |
| `delete_account_removed_title` | What we delete now | First `h2` in the card |
| `delete_account_removed_details` | Your email address, display name and password | List item |
| `delete_account_removed_settings` | Your language and the terms that you accepted | List item |
| `delete_account_removed_sessions` | Your logins on all devices | List item |
| `delete_account_removed_links` | The links in our emails and the count of failed logins | List item |
| `delete_account_kept_title` | What we keep for a while | Second `h2` |
| `delete_account_kept_records` | Security records with IP addresses, until they are 90 days old. They are no longer linked to your account. | List item |
| `delete_account_kept_id` | The ID of your account and the time of deletion, for 30 days, so that a backup cannot bring the account back | List item |
| `delete_account_kept_backups` | Backups, which may hold your data for up to 30 days | List item |
| `delete_account_kept_limits` | The limits on emails to your address, for about an hour | List item |
| `delete_account_privacy` | Read more in the privacy policy | Link to `/privacy`, last in the card |
| `form_password` | Password | Exists. Label of the only field |
| `delete_account_password_hint` | Enter your password to confirm. | Hint |
| `form_show_password` | Show password | Exists. Name of the button in the field |
| `delete_account_submit` | Delete my account | Button |
| `delete_account_busy` | Deleting… | Busy button, and announced |
| `delete_account_back` | Back to your account | Link to `/account`, below the form |

| State | What the player sees |
|---|---|
| Empty password | `error_field_required` at the field, `error_validation_failed` above the form |
| Too long | `error_field_password_too_long` at the field, the same message above |
| Wrong password | `delete_account_wrong_password` at the field: "This is not your password. Please check it and try again." `error_validation_failed` above the form. |
| Locked | `error_login_locked` above the form: "Too many attempts. Please wait 15 minutes or reset your password." Its link has the text `forgot_password_title`, "Reset your password", and leads to `/forgot-password`. |
| Over the limit | `error_too_many_requests_minutes` above the form, or `error_too_many_requests` without a time |
| Failed | `delete_account_failed` above the form: "We could not confirm that your account was deleted. Please try again in a moment." |
| Sending | As in "Form parts": the field is `readonly` and the button is busy |

- `delete_account_wrong_password` and `delete_account_failed` are new. `delete_account_failed` is for every failure without a text of its own, also when the web app or the API cannot be reached. It does not promise that nothing was deleted, because an answer can be lost after the deletion. Then the next try leads to the login page.
- **After a failed try**: The password is empty after an answer of a server and is never sent back. With a wrong field, focus moves to it. Otherwise focus stays and the message is announced. The browser title is `layout_page_title_error`, with and without JavaScript.
- The browser title is `layout_page_title` with `delete_account_title`. The field has `autocomplete="current-password"`. There is no sentence about required fields, as in other forms with one field.
- **Session ended**: Opening or sending the page leads to `/log-in?next=/account/delete`, which shows `log_in_needed`.
- Tab follows the order on the screen: header, the privacy link, the password field, the show button, the delete button, the link back, footer.

**`/account-deleted`**

One column of at most 448 px: the `h1` with its text below it, and a link with the look `second`. It is the only state and the same for everyone.

| Message key | English text | Where |
|---|---|---|
| `account_deleted_title` | Your account was deleted | `h1`, and the `{title}` of `layout_page_title` |
| `account_deleted_text` | You are logged out on all devices. An email to confirm this is on its way. | Below the `h1` |
| `error_page_home` | Go to the start page | Exists. Link to `/` |

**`/account`**

| Message key | English text | Where |
|---|---|---|
| `account_delete_link` | Delete account | Link to `/account/delete`, the last thing on the page |

The link stands below "Log out", after a 1 px `border` line with 24 px above and below it, so that it is apart from everyday actions. It has the look `text` of the link. The links to change the display name and password (US2 and US3) go between the card and "Log out", above the line.

**Email**

| Message key | English text |
|---|---|
| `email_account_deleted_subject` | Your account was deleted |

`email_account_deleted_text`, with the value `supportEmail` from the settings:

```text
Your {productName} account with this email address was deleted.

If you asked for this, you do not need to do anything.

If you did not ask for this, write to us at {supportEmail}. Someone may know your password. Change it wherever else you use it, and also the password of your email account.
```

The API adds `email_footer`, as to every email. The text has no link and no display name.

### Tests

| What | Where |
|---|---|
| Every scenario and edge case through the API | API acceptance tests |
| Another website, no session, another player's account (SC-003) | API acceptance tests for the session and the account; browser tests on the production build for another website |
| Nothing is left (SC-002) | An API acceptance test reads every column of every table and the logs, and searches for the address, name and hash. It gets the tables from the database, so a new table is included. |
| A failure part way | Integration test: an error in the last step leaves everything as it was, and no email is sent |
| Deletion together with login, logout, reset, name change, password change, sign-up and cleanup | Integration tests that hold one side open |
| A restored account is deleted again | Integration test with the statement in [contracts/restore.md](./contracts/restore.md) |
| Pages, keyboard and axe (SC-004) | Browser tests, also without JavaScript |
| Headers and no blocked content on new pages | The tests of 002 get the new addresses |
| Five people (SC-001) and the security review (SC-005) | People and the code reviewer, before merge |

These tests of 002 change on purpose: the text of the password notice, the version of the privacy policy, and the list of everything that `/account` shows, which gets the new links.

### Order of the stories

1. **Delete an account** comes first and brings the shared parts: the current password check, the locks, the page helper and the changed sender of emails.
2. **Change a password** reuses the password check.
3. **Change a display name** needs only the locks and the page helper.

The expected size is about 35 tasks.

## Dependencies

None are added.

## Risks

| Risk | Answer |
|---|---|
| Deletions after the newest copy of `DeletedAccounts` are forgotten if the whole database is lost | The deployment spec sets how often it is copied ([contracts/restore.md](./contracts/restore.md)). It must be done before the first real player signs up, as the spec says. |
| The time in `DeletedAccounts` matches the time of the `accountDeleted` record, so the two can be connected for 30 days | The ID leads to a person only together with a backup from before the deletion, which is also gone after 30 days. FR-007 asks for the ID and the time. The privacy policy names both. |
| A crash right after a deletion loses the final email or the notice | Accepted as in 002: the change counts, and storing the address of a deleted account would be worse. |
| A stranger who keeps causing the lock delays password change and deletion | Accepted in the spec. A password reset ends the lock. |
| A browser with several requests on their way during a password change can get "log in" for one of them, because the key changes | Rare, and logging in again helps. The gain is that a copied key stops working. |
| A new table with player data in a later feature forgets the deletion | The test for SC-002 searches all tables. Each later spec decides what a deletion does with its data. |
| The privacy policy is still a draft | The legal check before the public launch covers it, as in 002. |

## Complexity Tracking

No exceptions.
