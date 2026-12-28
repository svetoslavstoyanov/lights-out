# Implementation Plan: Accounts

**Branch**: `002-accounts` | **Date**: 2026-12-25 | **Spec**: [spec.md](./spec.md)

## Summary

Players sign up by email, confirm the address, log in and out, and reset a forgotten password. Every page also gets headers that protect it in the browser.

The browser talks only to the web app. Its forms are SvelteKit form actions, which call the .NET API and pass on one session cookie that page scripts cannot read. The API stores accounts with ASP.NET Core Identity in PostgreSQL. Sessions, email links and the login lock are small tables of our own, because the spec needs behaviour that Identity does not have. The reasons and sources are in [research.md](./research.md).

## Technical Context

**Language/Version**: TypeScript 6.0.3 on Node 26 LTS; C# on .NET 10 (LTS)

**Primary Dependencies**: The stack of 001, with ASP.NET Core Identity, MailKit, NSec and TanStack Form added. Reasons are under [Dependencies](#dependencies).

**Storage**: PostgreSQL 18. Five main tables, in [data-model.md](./data-model.md).

**Testing**: Vitest, xUnit v3 with Testcontainers, Playwright with axe

**Target Platform**: Current desktop browsers; pages also work at 320 px

**Project Type**: Web application in a monorepo

**Performance Goals**: 95% of 50 simultaneous logins answered within 1 second; 95% of emails handed over within 30 seconds; page limits in [docs/performance.md](../../docs/performance.md)

**Constraints**: No answer reveals whether an address has an account, with the one exception in FR-011; forms work without JavaScript; no text for players in API code; WCAG 2.2 AA

**Scale/Scope**: Ten pages, nine endpoints, five emails, one API process

No open `NEEDS CLARIFICATION` items remain.

## Constitution Check

Checked before research and again after the design. No violations.

| Principle | Result | How the plan meets it |
|---|---|---|
| I. Spec First | Pass | The spec is clarified and approved. |
| II. Small, Tested Slices | Pass | Each user story is one slice. QA writes its tests from the spec and contracts first. |
| III. Clean Boundaries | Pass | Account rules are in the API. Components only show state and collect input. |
| IV. A Simulation We Can Verify | Not applicable | No simulation yet. |
| V. Performance Is a Feature | Pass | The hashing method was measured against SC-002. The page size check covers the new pages. |
| VI. The Server Protects Shared Data | Pass | Every API endpoint needs a session unless it is marked as public. Rules are on the request models, and the browser's rules are generated from them. No social login and no roles yet. |
| VII. Ready for Every Language and Player | Pass | Emails use the same translation files as pages. The API sends codes only. |
| VIII. Our Own Identity | Pass | Emails and pages take the product name, domain and support address from the settings. |
| Technology and Structure | Pass | Identity, secure cookies, TanStack Form and generated Zod rules, as listed. A session key in a header can follow for mobile apps. |

## Project Structure

### Documentation (this feature)

```text
specs/002-accounts/
├── spec.md
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/
│   ├── openapi.yaml       # endpoints
│   ├── errors.md          # new error codes
│   ├── web.md             # pages, cookie, headers and emails
│   └── configuration.md   # new settings
└── tasks.md               # written by /speckit-tasks
```

### Source Code (repository root)

```text
apps/api/
├── src/LightsOut.Api/
│   ├── Accounts/          # account model, sign-up, confirm, reset, account details
│   ├── Sessions/          # log in, log out, authentication handler
│   ├── Passwords/         # Argon2id, common passwords and their list
│   ├── Security/          # login lock, connection limits, security records
│   ├── Email/             # queue, sender, texts
│   ├── Cleanup/           # hourly deletion
│   └── Data/              # AppDbContext and the new migration
└── tests/                 # as in 001
apps/web/
├── messages/en.json       # texts of pages and emails
└── src/
    ├── app.html           # unchanged unless the policy blocks something
    ├── hooks.server.ts    # headers for every answer
    ├── lib/
    │   ├── server/        # API client for a request, session cookie, headers, return address
    │   └── forms.ts       # shared form behaviour
    └── routes/            # the pages in contracts/web.md
packages/ui/src/           # text field, password field, checkbox, form message
scripts/                   # WEB_URL, and Mailpit for the browser tests
tests/e2e/browser/         # acceptance tests
docs/decisions/            # 0004 sessions, 0005 password hashing
```

**Structure Decision**: The structure of 001, with API code grouped by feature. No new package or .NET project.

## Design

### Logging in

```mermaid
sequenceDiagram
  participant B as Browser
  participant W as Web server
  participant A as API
  participant D as PostgreSQL
  B->>W: POST /log-in (form)
  W->>W: Check that the form came from our own page
  W->>A: POST /api/v1/sessions (visitor's address)
  A->>A: Check the limit of this connection
  A->>D: Count the attempt for this email address
  alt Locked
    A-->>W: 429 login_locked
  else Not locked
    A->>A: Check the password, also for an unknown address
    A->>D: Save the session and a security record
    A-->>W: 204 with the session cookie
    W-->>B: Cookie, then the page they came from
  end
```

### Signing up and confirming

```mermaid
sequenceDiagram
  participant B as Browser
  participant A as API (through the web server)
  participant Q as Email service
  B->>A: Sign up
  A->>A: Check the fields and the name, hash the password
  alt New or unconfirmed address
    A->>A: Create or replace the account, old links stop working
    A->>Q: Confirmation email
  else Confirmed address
    A->>A: Reserve the name, the account does not change
    A->>Q: "You already have an account"
  end
  A-->>B: The same answer in every case
  Q-->>B: Email with a link
  B->>A: Open the link: does it still work?
  B->>A: Submit the password
  A-->>B: Confirmed, go to log in
```

### Rules for the API

- **Private by default**: All endpoints are in one group that needs a session. Public ones are marked, and a test lists them, so a new endpoint cannot become public by accident. Unknown addresses still answer 404.
- **Same work for every address**: Sign-up always hashes the password. Requests for an email only add a job, and the email service finds out whether there is an account.
- **Display names**: The name is checked before the email address, except against the visitor's own unconfirmed sign-up. Signing up with the address of a confirmed account reserves the name (data-model.md, "Reserved name"), so that a second sign-up with this name does not show whether the address has an account. If two people take a name at the same moment, only the first succeeds and the second gets `taken`.
- **Limits of emails to one address**: Emails after reset requests, after sign-ups and after requests for a new confirmation link are counted separately. The last two have the same number, from `LIMIT_OTHER_EMAILS_PER_ADDRESS`. If they shared one counter, a stranger could see through a reserved name whether an address has an account, because requests for a link count only for unconfirmed accounts. Sign-up takes its place in one step with the check, before it changes anything, so that sign-ups at the same moment cannot pass together. For other requests, the email service takes the place once it knows that there is an email to send. A request that leads to no email does not count. When a limit is reached, the answer stays the same, nothing changes and earlier links keep working.
- **Newest link**: The email service saves the new link, sends the email, and marks the older links with the same purpose as replaced only when the mail provider has accepted it. If a try fails, it deletes the new link, and the older ones keep working. The next try starts again with a new link, so that the email that arrives last always has the one that works. A new sign-up replaces older links at once.
- **Password reset**: The API checks the rules for the new password, then the link, and only then hashes the password, so that requests without a valid link cost little. One transaction then sets the password, uses the link, ends all sessions and removes the lock. A refused password does not use up the link.
- **Reset for an unconfirmed account**: The email service sends "Finish signing up" with a link to `/sign-up`. It makes no reset link and does not change the account. This email counts as a reset email.
- **Error answers**: The error writer of 001 learns to use a code that an endpoint chose, and the new field `retryAfter`.
- **Time**: All code asks .NET's `TimeProvider` for the time, so that tests can move it forward by days.
- **Logs**: As in 001, without addresses, tokens or email addresses. An email that fails for good adds one line with the kind of email and the trace ID.

### Rules for the web app

- One helper makes the API client of a request. It adds the trace, the visitor's address and only the session cookie.
- One helper reads the session cookie from a login answer and sets it for the browser.
- The token of an email link is only in the page's address and in the body of the request to the API. The logs of 001 already leave addresses out.
- The version of the terms and privacy policy is written once in the web app and once in the API. If they differ, sign-up fails with `outdated`, and the sign-up test finds it.
- The terms and privacy policy are drafts. The privacy policy says that security records with IP addresses are kept for 90 days.

### Design work

The designer makes the pages in the Penpot file `lights-out` during each story, with all their states and texts, as in 001. Shared parts come first: text field, password field, checkbox, field error and form message. This plan gets the message tables when the designs are approved.

#### Form parts

The design is on the page **Form parts** in the Penpot file `lights-out`. The samples are 288 px wide, the room that a form has at 320 px, except three wider messages. An example form shows the parts together, with errors at 1280 and 320 px, and while sending at 320 px with text that is about 40% longer. Only colours differ in dark mode, so there are no dark boards. No new design tokens are needed.

| Message key | English text | Where |
|---|---|---|
| `form_all_required` | All fields are required. | Above the first field of a form with several fields to fill in |
| `form_show_password` | Show password | Name of the button in the password field |
| `form_password_hint` | Use at least 12 characters. | Hint of a new password |
| `form_links_new_tab` | The links open in a new tab. | Hint of a checkbox with links |

**Look**

| Part | Look and states |
|---|---|
| Field | Label in `text-base`, 600. Optional hint in `text-sm`, `muted-foreground`, 4 px below it. Then 8 px, the input, 8 px and the errors. The hint is above the input, where the lists of browsers and password managers do not cover it. |
| Input | `card` with a 1 px `input` border, 6 px corners, 12 px of space at the sides, text in `text-base`, at least 44 px high. It fills the width of the form. No placeholder. |
| Input, focus | The ring of all parts: 2 px of `ring` with a 2 px gap, around the border |
| Input, error | A 2 px `destructive` border, drawn inwards so that nothing moves, and the field error below. The focus ring goes around it. |
| Input, sending | `muted` with `muted-foreground` text and a dashed `input` border, like the disabled button |
| Password field | The same. The input and a button of 44 by 44 px share one border, so icons that a password manager puts into the input do not cover the button. Focus on the input puts the ring around both. Focus on the button puts it 4 px inside the button's edge. |
| Show password button | `eye` while the password is hidden and `eye-off` while it is shown, 20 px, `foreground` |
| Checkbox | A box of 24 by 24 px with 4 px corners, `card` and a 1 px `input` border, then 12 px and the label in `text-base`. The box stays beside the first line. On: `primary` with a `check` of 20 px in `primary-foreground`. Focus, error and sending as for the input. A hint and errors stand below the label, in line with it. |
| Field error | `triangle-alert`, 20 px, then 8 px and the text in `text-sm`, 500, all in `destructive`. Several errors stand below each other with 4 px between them, each with its icon. |
| Message above a form | The existing message. New is an optional link on its own line, 4 px below the text. |
| Submit button | The existing main button with its busy state. New is only that it can send a form. |

- A form is one centred column of at most 448 px (`max-w-md`), and the title of the page starts at the same left edge. There are 24 px between the parts of the form. The message is its first part, then the sentence about required fields in `text-base`, `muted-foreground`.
- Text sizes, spacing and control sizes are in `rem`. Labels, hints and errors wrap, also inside a long word.

**Behaviour**

- **Names and descriptions**: A `label` belongs to each input. `aria-describedby` names the hint, then the errors, and only those that exist. `aria-invalid` is always written, `true` or `false`.
- **Required**: Each required input has `required`, and the form has `novalidate`, so that the texts come from our messages and not from the browser. "Stay logged in" is a choice and has no `required`. The sentence is left out in forms with one field and in the login form.
- **Typing**: Inputs take `type`, `name`, `autocomplete` and a first value. They have no `maxlength`, because it would cut a pasted password without a word. Pasting is never blocked. All have `spellcheck="false"` and `autocapitalize="none"`, because they hold names, addresses and passwords.
- **Show password**: The button is `type="button"`, comes after the input with Tab, and has `aria-pressed`. Its name stays the same, so a screen reader says "Show password, pressed". It hides the password again before the form is sent.
- **Without JavaScript**: The button is not there, and the input fills the whole border. The component adds the button after it has started, without a change of size. Edge's own button (`::-ms-reveal`) is hidden only while ours is there.
- **Checkbox**: It is a real `input type="checkbox"`, so it works without JavaScript and Space changes it. The label is clickable 10 px above and below its line, which makes 44 px. Links in it keep their own click and open a new tab, so that what was typed is not lost. They use the look `inline` of the link, which wraps with the words around it.
- **Sending**: Text inputs are `readonly` and checkboxes have `aria-disabled="true"` and ignore changes. They are not `disabled`, because that takes away the keyboard focus and leaves values out of a form.
- **After a failed try**: With JavaScript, focus moves to the first wrong field, whose errors are then read. If only the message above the form explains it, focus stays and the layout's status element announces the message. When fields are wrong, the message above the form shows `error_validation_failed` too.
- **Colours that the visitor forces**: Borders, the check and the focus ring stay visible, because none of them is only a background or a shadow. Icons inherit their colour, because the browser does not replace one that is set on the icon itself.

#### Pages of user story 1

The design is on three pages of the Penpot file `lights-out`, in light mode at 1280 and 320 px. Only colours differ in dark mode. A state that changes little is drawn at one size, and then often without the header and footer.

| Penpot page | Shows |
|---|---|
| **Sign up** | `/sign-up`: empty, with wrong details, with a taken name, after the terms changed, over the limit and while sending. `/sign-up/sent`. |
| **Confirm email** | `/confirm-email`: the form, a wrong password, the lock and each link that fails. `/confirm-email/new`: the form, and after sending. `/log-in` after confirming. |
| **Terms and privacy** | `/terms` with example sections, also for `/privacy` |

`{title}` is the `h1` of the page. A text in *italics* is an example value.

**Titles, layout and shared texts**

| Message key | English text | Where |
|---|---|---|
| `layout_page_title` | {title} - {productName} | Browser title of every page below |
| `layout_page_title_error` | Error: {title} - {productName} | Browser title after a failed try, see "Behaviour of the pages" |
| `layout_account` | Account | Header, link to `/account` |
| `layout_terms` | Terms of use | Footer, link to `/terms` |
| `layout_privacy` | Privacy policy | Footer, link to `/privacy` |
| `form_email` | Email address | Label |
| `form_password` | Password | Label |
| `form_password_again` | Please enter your password again. | Error of the password in `/sign-up`, when the server refused the form for another reason |
| `check_email_title` | Check your email | `h1` of `/sign-up/sent`, and the `{title}` of the browser title of `/confirm-email/new` after sending |
| `sign_up_again` | Sign up again | Link to `/sign-up` |
| `confirm_email_ask_new` | Ask for a new link | Link to `/confirm-email/new` |

**`/sign-up`**

| Message key | English text | Where |
|---|---|---|
| `sign_up_title` | Sign up | `h1` |
| `form_all_required` | All fields are required. | Above the first field |
| `sign_up_email_hint` | We will send you a link to confirm it. | Hint of the email address |
| `form_password_hint` | Use at least 12 characters. | Hint of the password |
| `sign_up_display_name` | Display name | Label |
| `sign_up_display_name_hint` | 3 to 20 characters: letters a-z, digits, - and _. | Hint |
| `sign_up_age` | I am at least 16 years old. | Checkbox |
| `sign_up_accept` | I accept the {#terms}terms of use{/terms} and the {#privacy}privacy policy{/privacy}. | Checkbox. The two marked parts are links to `/terms` and `/privacy` in a new tab. |
| `form_links_new_tab` | The links open in a new tab. | Hint of that checkbox |
| `sign_up_submit` | Sign up | Button |
| `sign_up_busy` | Signing up… | Busy button, and announced |
| `sign_up_have_account` | Do you already have an account? | Below the button |
| `log_in_link` | Log in | Link to `/log-in` after it |

**`/sign-up/sent`**

| Message key | English text | Where |
|---|---|---|
| `check_email_title` | Check your email | `h1` |
| `sign_up_sent_text` | We are sending an email to the address that you entered. It tells you what to do next. | Paragraph |
| `sign_up_sent_password` | To confirm your email address, you will also need the password that you just chose. | Paragraph |
| `no_email_title` | No email after a few minutes? | `h2` above a list |
| `no_email_spam` | Look in your spam folder too. | First item |
| `no_email_wrong_address` | Was there a mistake in the address? Then sign up again with the right one. You will need another display name. | Second item, with the link `sign_up_again` |
| `no_email_ask_new` | Is the address right? Then ask for a new link. | Third item, with the link `confirm_email_ask_new` |
| `no_email_limit` | We send only a few emails per hour to one address. If you asked several times, please wait an hour. | Fourth item |

The first try keeps the display name for up to 7 days, so the right address needs another one. The page is the same for everyone and does not show the address.

**`/confirm-email`**

| Message key | English text | Where |
|---|---|---|
| `confirm_email_title` | Confirm your email address | `h1` |
| `confirm_email_text` | Enter the password that you chose when you signed up. | Below the `h1` |
| `form_password` | Password | Label of the only field, without a hint |
| `confirm_email_submit` | Confirm email address | Button |
| `confirm_email_busy` | Confirming… | Busy button, and announced |
| `error_wrong_password` | This is not the password that you chose when you signed up. If you forgot it, sign up again with the same email address to set a new one. | Message above the form, wrong password, with the link `sign_up_again` |
| `confirm_email_locked` | Too many attempts. Please wait 15 minutes before you try again. If you forgot your password, sign up again with the same email address to set a new one. You still need to wait before you confirm it. | Message above the form, for `login_locked`, with the link `sign_up_again` |
| `confirm_email_failed_title` | This link does not work | `h1` when the link fails |
| `confirm_email_link_used` | It has already been used, so your email address is confirmed. You can log in now. | Below that `h1`, for `link_used` |
| `error_link_replaced` | This link has been replaced. Please use the one in our newest email. | Below that `h1` |
| `error_link_expired` | This link is too old. Please ask for a new one. | Below that `h1` |
| `confirm_email_link_unknown` | Please check that the link is complete. If you signed up more than 7 days ago, please sign up again. | Below that `h1`, for `link_unknown` |

| The link is | First link, like the main button | Second link, like the second button |
|---|---|---|
| Used | `log_in_link` | `confirm_email_ask_new` |
| Replaced or expired | `confirm_email_ask_new` | None |
| Unknown, or missing in the address | `confirm_email_ask_new` | `sign_up_again` |

- Signing up again sets a new password but does not end the lock, so the text for the lock does not promise it.
- An unconfirmed account and its links are deleted after 7 days. An old link is then unknown, and a new one can no longer be sent.

**`/confirm-email/new`**

| Message key | English text | Where |
|---|---|---|
| `confirm_email_new_title` | Get a new confirmation link | `h1` |
| `confirm_email_new_text` | Enter the email address that you signed up with. | Below the `h1` |
| `form_email` | Email address | Label of the only field, without a hint |
| `confirm_email_new_submit` | Send a new link | Button |
| `confirm_email_new_busy` | Sending… | Busy button, and announced |
| `confirm_email_new_sent` | If this email address still needs to be confirmed, you will get an email with a new link in a few minutes. Only the newest link works. | Message above the form after sending, kind `information`, and announced |
| `no_email_title`, `no_email_spam`, `no_email_limit` | As in `/sign-up/sent` | Below the form after sending: the `h2` and the first two items |
| `no_email_confirmed` | Perhaps your email address is already confirmed. Then you can log in. | Third item, with the link `log_in_link` |
| `no_email_week` | Did you sign up more than 7 days ago? Then please sign up again. | Fourth item, with the link `sign_up_again` |

After sending, the form stays with the address in it, so that a mistake can be seen and corrected.

**`/log-in` after confirming**

| Message key | English text | Where |
|---|---|---|
| `log_in_title` | Log in | `h1` |
| `log_in_confirmed` | Your email address is confirmed. You can now log in. | Message, kind `success`, first part of the form, with `?done=confirmed`, and announced |

The form of this page is under "Pages of user story 2".

**`/terms` and `/privacy`**

| Message key | English text | Where |
|---|---|---|
| `terms_title` | Terms of use | `h1` of `/terms` |
| `privacy_title` | Privacy policy | `h1` of `/privacy` |
| `legal_version` | Version {version} | Below the `h1`, *2026-12-25*. It is the stored version as it is, not a date for reading. |
| `legal_draft` | This is a draft. It can still change. | Message, kind `information`, below the version |

T030 writes the texts of the sections with the keys `terms_{section}_title`, `terms_{section}_text`, `privacy_{section}_title` and `privacy_{section}_text`.

**Errors**

| Message key | English text | Where |
|---|---|---|
| `error_field_terms_required` | Please accept the terms of use and the privacy policy. | New. For `required` on `termsVersion` and `privacyVersion`. |
| `error_field_outdated` | The terms of use or the privacy policy have changed. Please read them and accept them again. | Changed. Reloading the page would lose what was typed. |
| `error_wrong_password` | See `/confirm-email` | Changed. It now says what helps when the password is forgotten. |

- All other `error_*` texts stay as they are in `en.json`. `error_field_required`, `error_field_invalid_email`, `error_field_too_long`, the errors of `password` and `displayName`, and `error_field_must_accept` stand at their fields. `error_validation_failed`, `error_too_many_requests_minutes`, `error_service_unavailable` and `error_internal_error` stand in the message above a form.
- `/confirm-email` does not use `error_login_locked`, `error_link_used` and `error_link_unknown`, but its own texts above.

**Emails**

| Message key | English text |
|---|---|
| `email_confirm_subject` | Confirm your email address |
| `email_account_exists_subject` | You already have an account |

`email_confirm_text`, with the values `displayName` and `link`:

```text
Someone signed up for {productName} with this email address and the display name {displayName}.

If this was you, open this link and enter the password that you chose:

{link}

The link works for 24 hours. If you got several of these emails, only the link in the newest one works.

If this was not you, please ignore this email. An account that is not confirmed cannot be used, and we delete it after 7 days.
```

`email_account_exists_text`, with the values `logInLink` and `resetLink`:

```text
Someone tried to sign up for {productName} with this email address. You already have an account with it, and we did not change your account.

If this was you, log in here:

{logInLink}

If you forgot your password, set a new one here:

{resetLink}

If this was not you, you do not need to do anything. The other person has no access to your account, and we did not tell them that it exists.
```

- The API adds the existing `email_footer` to both. In `en.json`, a line break is `\n`.
- `logInLink` leads to `/log-in` and `resetLink` to `/forgot-password`, as in [contracts/web.md](./contracts/web.md). `/forgot-password` exists from user story 3 on.
- Each link stands alone on its line, without a full stop, so that email programs find its end.
- No other message key may start with `email_`, because the API reads all of them.

**Layout of the pages**

- **Forms and their results**: One column of at most 448 px, as in "Form parts". A text below the `h1` belongs to the page title part. The links below a failed link stand beside each other, and below each other in full width below `sm`, as on the error pages.
- **Lists of "No email after a few minutes?"**: An `h2` in `text-xl`, 600, then 12 px and a `ul` with 12 px between its items. A link of an item stands on its own line, 4 px below the text.
- **`/terms` and `/privacy`**: One column of at most 640 px (`max-w-160`), as on the start page. The version is in `text-sm`, `muted-foreground`, 12 px below the `h1`. Then 24 px, the message, and 32 px before each `h2` in `text-xl`, 600. Paragraphs and lists are in `text-base`, with 12 px between them.
- **Header**: The product name stays on the left. "Account" stands on the right in `text-base`, 600, in the font of the text, with the look `quiet`. If both do not fit, "Account" moves below the name. It comes after the product name with Tab.
- **Footer**: Support, then "Terms of use", "Privacy policy" and "Licences", then the version. The three links have 16 px between them and may wrap. There are 24 px before them, or 8 px below `sm`, where they have their own line.

**Behaviour of the pages**

- **Browser title after a failed try**: `layout_page_title_error`, with and without JavaScript, as long as the message of the failed try is shown. That is also so when a check in the browser stops the sending: the message `error_validation_failed` appears then too. Without JavaScript, the title is the first thing that a screen reader says about the new page. A link that does not work is not a failed try: its `h1` already says it.
- **Password after a failed try**: The server never sends a password back, so the field is empty. In `/sign-up` it then shows `form_password_again`, unless it has an error of its own. Without this, the next try would fail for a reason that nobody sees. When a check in the browser finds the problem, nothing is sent and the password stays.
- **Focus after a failed try in `/sign-up`**: It moves to the first field with an error, and `form_password_again` counts as one. A message other than `error_validation_failed` is announced as well. In `/confirm-email`, a wrong password and the lock are explained by the message alone, so focus stays and the message is announced.
- **Terms and versions**: The form has the two versions in hidden fields, so that the server gets the ones that the visitor saw. Without the check mark, the server action sends no versions, which gives `required` for both. Both have the same text, which is shown once. After `outdated`, the form comes back with the current versions and without the check mark, because the visitor has not accepted the new ones. Everything else stays, except the password.
- **Checks in the browser**: A field is checked when the visitor leaves it with something in it, and all are checked before sending. A field with an error is checked again with each change. The web app is stricter than the API with email addresses: it also refuses `name@example` and letters outside a-z before the `@`, in the browser and on its server. `taken`, `too_common` and `outdated` come from the server and go away when the field changes.
- **A link that fails**: The page finds out when it opens, before it asks for the password. If the link fails only after sending, the same page appears, and focus moves to its `h1`. A `token` that is too long counts as unknown.
- **The API cannot be reached**: When a page with a link opens, the error page of 001 appears. After sending a form, it is the message above the form. The same message appears, and everything stays, when the browser cannot reach the web server.
- **`autocomplete`**: `email` for the email address, `new-password` in `/sign-up`, `current-password` in `/confirm-email`, and `nickname` for the display name.
- **Links inside a text**: `sign_up_accept` uses the markup of Paraglide 3.5.1. `m.sign_up_accept.parts()` returns the texts and marks in the order of the language, so it needs no new package. The generator of the test language keeps the marks.

#### Pages of user story 2

`/log-in` and `/account` use only the existing parts and tokens. The design is on the Penpot pages **Log in** and **Account**, in light mode at 1280 and 320 px.

**`/log-in`**

One column as in "Form parts": the `h1`, at most one message, the email address, the password, "Stay logged in", the button, and then the line with the link to `/sign-up`. There is no sentence about required fields and no hint.

| Message key | English text | Where |
|---|---|---|
| `log_in_title` | Log in | `h1` |
| `log_in_confirmed` | Your email address is confirmed. You can now log in. | Exists. Message, kind `success`, with `?done=confirmed` |
| `log_in_needed` | Log in to see your account. | New. Message, kind `information`, when `next` is `/account` |
| `form_email` | Email address | Label |
| `form_password` | Password | Label |
| `log_in_stay` | Stay logged in | New. Checkbox, not checked at first and not required |
| `log_in_submit` | Log in | New. Button |
| `log_in_busy` | Logging in… | New. Busy button, and announced |
| `log_in_no_account` | Do you not have an account yet? | New. Below the form |
| `sign_up_link` | Sign up | New. Link to `/sign-up` after it |
| `error_invalid_credentials` | The email address or password is wrong, or the email address is not confirmed yet. Please check what you typed and try again. | Changed. Message above the form, kind `error`, for `invalid_credentials` |
| `log_in_new_confirmation` | Get a new confirmation email | New. Link of that message, to `/confirm-email/new` |
| `error_login_locked` | Too many attempts. Please wait 15 minutes or reset your password. | Exists. Message above the form, for `login_locked`, without a link for now |
| `error_too_many_requests_minutes` | Too many attempts. Please try again in {minutes} minutes. | Exists. Message above the form, for `too_many_requests`, as in `/sign-up` |

- **One message for every failed login**: A wrong password, an unknown address and an address that is not confirmed give the same text and the same link (FR-011). It says "the email address", never "your account", so it does not suggest that there is one. The link says what it gets, also when read on its own.
- **Locked**: The same for every address (FR-009), and without the link to a new confirmation email, which does not help here. `/forgot-password` arrives with story 3, so the message has no link to it yet. Its words about a reset stay, because US2-AS7 asks for them, and this branch reaches `develop` only with story 3. T043 designs, and T048 builds, a link to `/forgot-password` in this message and one that the form always shows, with their texts.
- **Arriving from `/account`**: `log_in_needed` says why the login page opened, for example after the header link or after a session ended. It also makes a visible change when "Account" is chosen on `/log-in`. It does not say that a session ended, because the page does not know that.
- **Messages of arrival**: `log_in_confirmed` and `log_in_needed` are announced after a navigation without a new page, as `log_in_confirmed` is now. Only one is shown; `log_in_confirmed` wins. The first try takes them away, so that the page never shows two messages.
- **Checks**: Email address as in the other forms (`error_field_required`, `error_field_invalid_email`, `error_field_too_long`). The password is only required and at most 128 characters (`error_field_password_too_long`). Its length and characters are otherwise never checked here, as [contracts/errors.md](./contracts/errors.md) says.
- **After a failed try**: The email address and "Stay logged in" stay. The password is empty after an answer of a server and is never sent back. It gets no `form_password_again`, because an empty password is then named at its field by the next try. The rules of story 1 apply to the rest: with a wrong field, focus moves to the first one and the message is `error_validation_failed`. When only the message explains the try, focus stays and the message is announced. The browser title is `layout_page_title_error`, with and without JavaScript.
- **Sending**: As in "Form parts": the inputs are `readonly`, the checkbox has `aria-disabled` and the button is busy.
- **The API cannot be reached**: The page itself opens. After sending, `error_service_unavailable` is the message above the form, and `error_internal_error` for an unexpected failure. The email address and the check mark stay.
- **`autocomplete`**: `username` for the email address, which has `type="email"`, and `current-password` for the password. `username` is what password managers look for in a login form ([web.dev](https://web.dev/articles/sign-in-form-best-practices)).
- **A player who is logged in** and opens `/log-in` sees the same form.
- **After logging in**: Without `next`, also right after confirming, the login leads to `/account`. An address of another website leads to `/`. See [contracts/web.md](./contracts/web.md).

**`/account`**

One column of at most 448 px: the `h1`, a card with the two details as a `dl`, and the button "Log out". The page shows nothing else.

| Message key | English text | Where |
|---|---|---|
| `account_title` | Your account | New. `h1` |
| `sign_up_display_name` | Display name | Exists. First term of the list |
| `form_email` | Email address | Exists. Second term |
| `account_log_out` | Log out | New. Button, with the look `second` |
| `account_log_out_busy` | Logging out… | New. Busy button, and announced |
| `account_log_out_failed` | We could not log you out, so you may still be logged in. Please try again in a moment. | New. Message above the card, kind `error` |

- **Look**: A term is in `text-sm`, `muted-foreground`, its value in `text-base` below it, with 16 px between the two pairs. Values wrap anywhere, so a long email address fits at 320 px. The button is as wide as its text, and below `sm` as the column. It has the second look, because leaving is not what the page is for.
- **States**: The page is rendered by the server, so it has no loading state, and an account always has both values. When it opens and the API cannot be reached, the error page of 001 appears.
- **Log out**: A form with a `POST`, so it works without JavaScript. It leads to `/`, also when the session has already ended, without a message ([contracts/web.md](./contracts/web.md)).
- **Log out fails**: The details and the button stay, focus stays on the button, the message is announced and the browser title is `layout_page_title_error`. The same text appears for every failure, also when the browser cannot reach the web server. It says "may", because an answer can be lost after the session has ended. A player on a shared computer must not believe that they are logged out.

**Both pages**

- The browser title is `layout_page_title`, with `log_in_title` or `account_title`.
- The header link "Account" stays the same and has no mark for the current page. On `/account` it opens the same page. On `/log-in` it leads to `/account` and from there to `/log-in?next=/account`, which shows `log_in_needed`.
- Tab follows the order on the screen: header, the link of a message, the fields and the show button, the checkbox, the button, the link below, footer.

#### Pages of user story 3

`/forgot-password`, `/reset-password` and the new parts of `/log-in` use only the existing parts and tokens, in the style of `/confirm-email` and `/confirm-email/new`. The design is on the Penpot pages **Forgot password**, **Reset password** and, in new boards, **Log in**, in light mode at 1280 and 320 px. Only colours differ in dark mode.

**`/forgot-password`**

One column as in "Form parts": the `h1` with the text below it, the message, the email address and the button. After sending, the list "No email after a few minutes?" follows.

| Message key | English text | Where |
|---|---|---|
| `forgot_password_title` | Reset your password | New. `h1` |
| `forgot_password_text` | Enter the email address of your account. We will send you an email about your password. | New. Below the `h1` |
| `form_email` | Email address | Label of the only field, without a hint |
| `forgot_password_submit` | Send reset email | New. Button |
| `confirm_email_new_busy` | Sending… | Exists. Busy button, and announced |
| `forgot_password_sent` | If an account uses this email address, you will get an email in a few minutes. It tells you what to do next. If you asked more than once, use the newest one. | New. Message above the form after sending, kind `information`, and announced |
| `check_email_title` | Check your email | Exists. The `{title}` of the browser title after sending |
| `no_email_title`, `no_email_spam`, `no_email_limit` | As in `/sign-up/sent` | Below the form after sending: the `h2` and the first two items |
| `forgot_password_no_account` | Is there no account with this address yet? Then you will get no email. | New. Third item, with the link `sign_up_link` |

- **The same for every address** (FR-011): The page does not say which email is sent, or that one is sent at all. A confirmed account gets the reset link, an unconfirmed one the way to sign up again, and an unknown address nothing. The third item is shown to everyone.
- **After sending**: As on `/confirm-email/new`. The form stays with the address in it. The message and the list disappear while the next try is sent, and after one that failed.
- **Errors**: At the field, `error_field_required`, `error_field_invalid_email` and `error_field_too_long`, checked as in the other forms, with `error_validation_failed` above the form. Above the form also `error_too_many_requests_minutes`, `error_service_unavailable` and `error_internal_error`. The address stays.
- **`autocomplete`**: `email`, as on `/confirm-email/new`.

**`/reset-password`**

| Message key | English text | Where |
|---|---|---|
| `reset_password_title` | Set a new password | New. `h1` |
| `reset_password_text` | When you save it, you are logged out on all your devices. | New. Below the `h1` |
| `reset_password_new` | New password | New. Label of the only field |
| `form_password_hint` | Use at least 12 characters. | Exists. Hint |
| `reset_password_submit` | Save new password | New. Button |
| `reset_password_busy` | Saving… | New. Busy button, and announced |
| `confirm_email_failed_title` | This link does not work | Exists. `h1` when the link fails |
| `reset_password_link_used` | It has already been used. You can log in with your new password, or ask for a new link. | New. Below that `h1`, for `used` |
| `error_link_replaced` | This link has been replaced. Please use the one in our newest email. | Exists. Below that `h1` |
| `error_link_expired` | This link is too old. Please ask for a new one. | Exists. Below that `h1` |
| `reset_password_link_unknown` | Please check that the link is complete, or ask for a new one. | New. Below that `h1`, for `unknown` |

| The link is | First link, like the main button | Second link, like the second button |
|---|---|---|
| Used | `log_in_link` | `confirm_email_ask_new`, to `/forgot-password` |
| Replaced, expired, unknown, or missing in the address | `confirm_email_ask_new`, to `/forgot-password` | None |

- **The new password**: The rules and texts of sign-up: `error_field_required`, `error_field_password_too_short`, `error_field_password_too_long`, `error_field_password_invalid_characters`, and from the server `error_field_too_common`. A refused password does not use up the link, so the form stays and can be sent again. `autocomplete` is `new-password`. The password is typed once; the show button is there to check it.
- **After a failed try**: As on `/log-in`: the password is empty after an answer of a server and is never sent back, without `form_password_again`. With a field error, focus moves to the field. `error_service_unavailable` and `error_internal_error` stand above the form.
- **A link that fails**: As in "Behaviour of the pages" of story 1: found when the page opens, and also after sending, when focus moves to the new `h1`. The password is checked first, so with a refused password the field error shows, and the next try shows the link. A `token` that is too long counts as unknown. The browser title has `confirm_email_failed_title` then, without "Error:". When the page opens and the API cannot be reached, the error page of 001 appears.
- **After success**: `/log-in?done=reset`. The page does not log the player in.

**`/log-in`, new parts**

| Message key | English text | Where |
|---|---|---|
| `log_in_reset` | Your password was changed. You can now log in. | New. Message, kind `success`, with `?done=reset`, and announced |
| `log_in_forgot` | Forgot your password? | New. Link to `/forgot-password`, always shown |
| `forgot_password_title` | Reset your password | Link of the message `error_login_locked`, for `login_locked`, to `/forgot-password` |

- **The link that is always there**: Below the button, on its own line above "Do you not have an account yet?", with 12 px between the two lines. It stays outside the order of the fields, so Tab goes from the password to the checkbox and the button as before.
- **Which message of arrival**: `done` wins over `next`: `log_in_confirmed` for `done=confirmed` and `log_in_reset` for `done=reset`, then `log_in_needed`. Any other `done` is ignored. The rest is as in story 2: only one message shows, and the first try takes it away.
- **Tab**: header, the link of a message, the fields and the show button, the checkbox, the button, "Forgot your password?", "Sign up", footer.

**Both new pages**

- The browser title is `layout_page_title`, and `layout_page_title_error` after a failed try, with and without JavaScript.
- Sending is as in "Form parts". Both forms have one field, so there is no sentence about required fields.
- Both work without JavaScript. A player who is logged in sees the same pages.

**Emails**

| Message key | English text |
|---|---|
| `email_password_reset_subject` | Reset your password |
| `email_finish_sign_up_subject` | Finish signing up |
| `email_password_changed_subject` | Your password was changed |

`email_password_reset_text`, with the value `link` to `/reset-password?token=…`:

```text
Someone asked to reset the password of the {productName} account with this email address.

If this was you, open this link and choose a new password:

{link}

The link works for 1 hour. If you got several of these emails, only the link in the newest one works.

If this was not you, please ignore this email. Your password stays as it is.
```

`email_finish_sign_up_text`, with the value `signUpLink` to `/sign-up`:

```text
Someone asked to reset the password for this email address at {productName}. Signing up with this address was not finished, so there is no password to reset.

If this was you, sign up again and choose a new password:

{signUpLink}

Then open the link in the email that we send you after that.

If this was not you, you do not need to do anything. An account that is not confirmed cannot be used, and we delete it 7 days after the latest sign-up.
```

`email_password_changed_text`, with the value `resetLink` to `/forgot-password`:

```text
The password of your {productName} account was changed, and you were logged out on all your devices.

If this was you, you do not need to do anything.

If this was not you, set a new password now:

{resetLink}

Also change the password of your email account, because someone else may be able to read your emails.
```

The API adds `email_footer` to all three, and the rules under "Emails" of story 1 apply.

**Additions to `/privacy`**

T048 makes these three changes in `apps/web/messages/en.json`. The documents are not public yet, so their version stays.

| Message key | Change |
|---|---|
| `privacy_sessions_text` | Add to the end of the first paragraph: "Only opening or using a page that needs a login, such as your account page, counts as using the session. Public pages do not count." |
| `privacy_limits_text` | Replace "After the right password, we delete the note. Otherwise, we delete it within about two hours." with "After the right password, we delete the note. If your email address is not confirmed yet, a login with the right password counts like a wrong one, so the note stays. We delete all notes that are left within about two hours." |
| `privacy_emails_text` | Add a second paragraph: "Some of these emails have a link that works only once. We store only a hash of the link, with when we made it, when it stops working, and when it was used or replaced by a newer one. We delete this about 7 days after the link stops working, or earlier together with the account." |

### Tests

| What | Where |
|---|---|
| Every scenario and edge case through the API | API acceptance tests, with a small SMTP receiver or Mailpit in a container |
| Same status and body for known and unknown addresses (SC-004) | API acceptance tests that compare whole answers |
| 50 logins at the same moment from 50 connections (SC-002) | API acceptance test |
| Emails within 30 seconds (SC-003) | API acceptance test |
| Pages, keyboard and axe (SC-005) | Browser tests, also without JavaScript |
| Headers on a page, a redirect, an unknown page, an unexpected error and the plain error page; no blocked content on any page (SC-007) | Browser tests, with a unit test for the last error page and for HTTPS |
| The first-time test with five people (SC-001) and the security review (SC-006) | People and the code reviewer, before merge |

- The browser tests' copy keeps the normal limits. Each test uses its own connection address and email addresses, so tests do not use up each other's limits.

## Dependencies

| Dependency | Why it is needed |
|---|---|
| `Microsoft.AspNetCore.Identity.EntityFrameworkCore` 10.0.16 | Accounts, as the constitution says; MIT |
| `NSec.Cryptography` 26.4.0 | Argon2id. .NET 10 has no own version, and its PBKDF2 is too slow for SC-002 at the advised strength; MIT, brings `libsodium` (ISC) |
| `MailKit` 5.2.0 | Sends email. Microsoft advises against its own class; MIT |
| `@tanstack/svelte-form` 1.33.6 | Checks in forms, as the constitution says; MIT |
| SecLists 2026.2, one file | The list of common passwords; MIT |

All are added to `docs/licences.md` before use.

## Legal check before public launch

The drafts of T030 say only what the software does. They leave out what a lawyer has to add or decide:

- Who runs the service, with name and address
- The legal basis for each use of data, also for the 90-day records and the language cookie, and whether accepting a privacy policy is the right wording at sign-up
- The rights of players, how fast a request is answered, and how support checks who is asking
- What happens to security records and backups after a request for deletion
- The mail and hosting providers, their countries, and the agreements with them
- Liability, governing law, removing accounts, ending the service, and how players hear about changed terms
- Whether the age limit of 16 fits every market

Check two things at the first deployment, because they would make the drafts untrue: the hosting must not log IP addresses, and the mail provider must not add tracking to emails. T042 and T049 compare the texts about sessions and password resets with what was built. A change of a text needs a new version in `legal.ts` and `LegalVersions.cs` once the documents are public.

## Risks

| Risk | Answer |
|---|---|
| Within an hour after somebody signed up with an address, a stranger can notice it: of three sign-ups with this address, the third is over the limit and reserves no name | Accepted on 2026-12-27: it shows only a sign-up of the last hour, and the owner gets an email for each try within the limit. |
| Sign-up takes about 0.35 ms more or less for an address with a confirmed account than for others | Accepted on 2026-12-27: with 3 sign-ups per hour for each address, the difference is too small to measure reliably over the internet. |
| A failed login takes about 0.5 ms longer for an address with an account than for others, of about 51 ms | Accepted on 2026-12-27: with 5 attempts in 15 minutes for each address, the difference is too small to measure reliably over the internet. |
| Emails are sent one at a time. Someone who asks for a reset for another address and at once for their own can time their own email, and guess from it whether the other address has an account. With a local mail server, it took 48 instead of 31 ms | Accepted on 2026-12-28: 3 reset emails per hour for each address and 10 requests per hour for each connection slow this down, and the owner of the account gets an email with each try. Sending several emails at once would hide most of it. The same works with requests for a new confirmation link, and shows an unconfirmed account. |
| A stranger who signs up 3 times in an hour with someone's unregistered address blocks the sign-up of the owner for that hour: the page says "Check your email", but no email comes and nothing changes. Three requests an hour keep this going | Accepted on 2026-12-28: it needs constant effort against one person, gives no access to anything, and the emails tell the owner that someone uses the address. |
| A player who has not confirmed the address does not learn this for certain at login | Accepted on 2026-12-26: the message names it as a possible reason and links to a new confirmation email. An exact message would show strangers whether an address has an account. |
| A stranger can lock a player's login and ask for 3 reset emails an hour in their name, so that the player's own request sends nothing | Accepted. Those reset emails arrive in the player's inbox, and the newest link works for an hour. Sign-ups cannot use up reset emails, because these have their own limit. |
| Signing up with a taken display name and someone else's **unconfirmed** address succeeds if both belong together. It confirms a guess of both. | Accepted on 2026-12-25 as the exception in FR-011: it needs both values and works for at most 7 days. Without it, a player could not sign up again with the same name. |
| We wrote the session code ourselves | It is small, follows OWASP and has its own tests. The security review looks at it first. |
| TanStack Form with form actions is not documented | The sign-up form proves it first. The fallback is in [research.md](./research.md#10-forms). |
| New form code makes pages larger | `scripts/page-size.ts` checks them against 150 KB on every pull request. |
| The feature has 53 tasks, more than the usual 40 | Accepted on 2026-12-25: a person decided to keep it whole. |

## Complexity Tracking

No exceptions.
