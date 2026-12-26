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
- **Limits of emails to one address**: Emails after a reset request have their own counter, and all other emails share one. Sign-up takes a place in the shared one, in one step with the check, before it changes anything, so that sign-ups at the same moment cannot pass together. For other requests, the email service takes the place once it knows that there is an email to send. A request that leads to no email does not count. When a limit is reached, the answer stays the same, nothing changes and earlier links keep working.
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

**For the design of the pages (T017)**

- `error_field_required` ("Please fill this in.") does not fit terms that are not accepted. The drawing says "Please accept this to continue.", which has no message key yet.
- Without JavaScript, nothing announces that a form failed. A browser title that starts with "Error:" could say it.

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

## Risks

| Risk | Answer |
|---|---|
| A player who has not confirmed the address does not learn this for certain at login | Accepted on 2026-12-26: the message names it as a possible reason and links to a new confirmation email. An exact message would show strangers whether an address has an account. |
| A stranger can lock a player's login and ask for 3 reset emails an hour in their name, so that the player's own request sends nothing | Accepted. Those reset emails arrive in the player's inbox, and the newest link works for an hour. Sign-ups cannot use up reset emails, because these have their own limit. |
| Signing up with a taken display name and someone else's **unconfirmed** address succeeds if both belong together. It confirms a guess of both. | Accepted on 2026-12-25 as the exception in FR-011: it needs both values and works for at most 7 days. Without it, a player could not sign up again with the same name. |
| We wrote the session code ourselves | It is small, follows OWASP and has its own tests. The security review looks at it first. |
| TanStack Form with form actions is not documented | The sign-up form proves it first. The fallback is in [research.md](./research.md#10-forms). |
| New form code makes pages larger | `scripts/page-size.ts` checks them against 150 KB on every pull request. |
| The feature has 51 tasks, more than the usual 40 | Accepted on 2026-12-25: a person decided to keep it whole. |

## Complexity Tracking

No exceptions.
