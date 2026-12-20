# Feature Specification: Accounts

**Project**: Lights Out

**Feature Branch**: `002-accounts`

**Created**: 2026-12-20

**Status**: Draft

**Input**: User description: "Authentication and authorization first: sign up and log in by email or Google, reset a password, USER and ADMIN roles, and a profile with language choice and account deletion."

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Sign up by email (Priority: P1)

A visitor creates an account with an email address, password and display name, then confirms the email address through a link.

**Why this priority**: Every other part of this feature needs an account with a confirmed owner.

**Independent Test**: Sign up with a new address, open the link in the received email and see the account confirmed.

**Acceptance Scenarios**:

1. **Given** a visitor with a new email address, **When** they submit valid details, **Then** the account is created as unconfirmed and a confirmation email is sent.
2. **Given** an unconfirmed account, **When** the player opens a valid confirmation link and confirms, **Then** the account is confirmed and they can log in.
3. **Given** an email address that already has an account, **When** someone signs up with it, **Then** they see the same message as for a new address, and the owner is told by email.
4. **Given** an expired or used link, **When** the player opens it, **Then** they see why it failed and can ask for a new one.
5. **Given** invalid details, **When** the form is submitted, **Then** each problem is shown next to its field and nothing already typed is lost, except the password.

---

### User Story 2 - Log in and out (Priority: P1)

A player with a confirmed account logs in, stays logged in between visits if they choose to, and can log out.

**Why this priority**: Without it, an account has no use.

**Independent Test**: Log in with a confirmed account, reload the page, log out and check that private pages are no longer available.

**Acceptance Scenarios**:

1. **Given** a confirmed account, **When** the player enters the right details, **Then** they are logged in and returned to the page they came from.
2. **Given** wrong details, **When** the player tries to log in, **Then** one general message appears that does not say whether the email address exists.
3. **Given** the right password for an unconfirmed account, **When** the player logs in, **Then** access is refused and they can ask for a new confirmation email.
4. **Given** "Stay logged in" is selected, **When** the player reopens the browser, **Then** they are still logged in.
5. **Given** a logged-in player, **When** they log out, **Then** that session stops working immediately, including in other tabs.

---

### User Story 3 - Reset a password (Priority: P2)

A player who forgot their password receives a link by email and sets a new one.

**Why this priority**: Players will forget passwords, and without this they lose their account.

**Independent Test**: Ask for a reset, set a new password through the link and log in with it.

**Acceptance Scenarios**:

1. **Given** any email address, **When** a reset is requested, **Then** the same message is shown whether or not an account exists.
2. **Given** a valid reset link, **When** a new password is set, **Then** the old password stops working and all existing sessions end.
3. **Given** a completed reset, **When** it finishes, **Then** the player is told by email that their password changed.

---

### User Story 4 - Continue with Google (Priority: P2)

A visitor signs up or logs in with a Google account instead of a password.

**Why this priority**: It makes joining faster, but email login already covers the basic need.

**Independent Test**: Use a Google account with a new email address, choose a display name and arrive logged in.

**Acceptance Scenarios**:

1. **Given** a new Google user, **When** they approve the login, **Then** they choose a display name, accept the terms and have a confirmed account.
2. **Given** a confirmed account with the same email address, **When** its owner logs in with Google and Google reports the address as verified, **Then** Google is added to that account and the owner is told by email.
3. **Given** an unconfirmed account with the same email address, **When** the verified Google owner logs in, **Then** they get the account and its earlier password no longer works.
4. **Given** the Google page, **When** the visitor cancels, **Then** they return to the login page with a clear message.
5. **Given** a Google address that is not verified, **When** the visitor continues, **Then** no account is created or linked.

---

### User Story 5 - Separate players from admins (Priority: P2)

The owner creates the first admin. Admins can see the list of users and give or remove the ADMIN role.

**Why this priority**: Later admin features depend on safe roles, but normal players can use their accounts without them.

**Independent Test**: Create the first admin, give the role to a second user and check that a normal player cannot reach any admin page or action.

**Acceptance Scenarios**:

1. **Given** a new installation, **When** the owner runs the setup command for a confirmed account, **Then** that account becomes ADMIN.
2. **Given** a player without the role, **When** they open an admin page or call an admin action directly, **Then** access is refused.
3. **Given** an admin, **When** they give or remove the role, **Then** the change works within one minute and appears in the audit log.
4. **Given** only one admin, **When** someone tries to remove that role or delete that account, **Then** the action is refused with a reason.

---

### User Story 6 - Manage a profile (Priority: P3)

A player changes their display name, language and password, and sees which login methods are connected.

**Why this priority**: Useful, but not needed to start playing.

**Independent Test**: Change each value, log out, log in again and check that the changes stayed.

**Acceptance Scenarios**:

1. **Given** a logged-in player, **When** they change their display name to a free one, **Then** it is updated everywhere it is shown.
2. **Given** a password change, **When** it succeeds, **Then** all other sessions end and the player is told by email.
3. **Given** a Google-only account, **When** the player adds a password, **Then** they can use either method.
4. **Given** one remaining login method, **When** the player tries to remove it, **Then** the action is refused with a reason.

---

### User Story 7 - Delete an account (Priority: P3)

A player permanently deletes their account and personal data.

**Why this priority**: Players have a right to it and it must exist before public launch, but it does not block development.

**Independent Test**: Delete an account, then check that login fails and the email address can be used again.

**Acceptance Scenarios**:

1. **Given** a logged-in player, **When** they ask to delete the account, **Then** they see what will be removed and must prove their identity again.
2. **Given** a confirmed deletion, **When** it completes, **Then** personal data is removed, all sessions end and a final email is sent.

### Edge Cases

- The email cannot be sent: the account is kept, and the player can ask for the email again.
- Several confirmation or reset emails are requested: only the newest link works.
- An email program opens links automatically: a link alone does not complete the action, and the player must press a button.
- Two people choose the same display name at the same moment: only one succeeds, and the other sees a clear message.
- Email addresses differ only in upper and lower case: they count as the same address.
- Google is unavailable: email login keeps working.
- A role is removed while an admin page is open: the next action is refused.
- A login return address points to another website: it is ignored, and the player goes to the home page.

## Account States

```mermaid
stateDiagram-v2
  [*] --> Unconfirmed: Sign up by email
  [*] --> Confirmed: Sign up with verified Google address
  Unconfirmed --> Confirmed: Confirm email
  Unconfirmed --> Confirmed: Log in with matching verified Google address
  Unconfirmed --> [*]: 7 days without confirmation
  Confirmed --> Locked: 5 failed logins in 15 minutes
  Locked --> Confirmed: 15 minutes pass or password reset
  Confirmed --> [*]: Delete account
```

## Requirements *(mandatory)*

### Functional Requirements

**Sign-up and confirmation**

- **FR-001**: Visitors MUST be able to sign up with an email address, password and display name.
- **FR-002**: Passwords MUST have 12 to 128 characters and MUST NOT be on a list of common passwords. No rules about symbols or capital letters apply.
- **FR-003**: Display names MUST have 3 to 20 characters and be unique, ignoring upper and lower case.
- **FR-004**: Email accounts MUST be confirmed before the first login.
- **FR-005**: Confirmation links MUST work once and expire after 24 hours. Unconfirmed accounts are deleted after 7 days.
- **FR-006**: Visitors MUST accept the terms and privacy policy, and confirm that they are at least 16, before an account is created.

**Login and sessions**

- **FR-007**: Players MUST be able to log in by email or Google and log out.
- **FR-008**: A session MUST end when the browser closes, or after 14 days without activity if "Stay logged in" was selected.
- **FR-009**: The system MUST lock password login for 15 minutes after 5 failed attempts within 15 minutes. Google login and password reset keep working.
- **FR-010**: The system MUST limit repeated sign-up, login and email requests from one source.
- **FR-011**: Sign-up, login and reset messages MUST NOT reveal whether an email address has an account.
- **FR-012**: Page scripts MUST NOT be able to read login credentials or session keys.

**Password reset and Google**

- **FR-013**: Reset links MUST work once and expire after 1 hour. A reset ends all sessions.
- **FR-014**: Google MUST be linked to an existing account only when Google reports the address as verified.
- **FR-015**: When a verified Google owner takes over an unconfirmed account, its earlier password and sessions MUST be removed.

**Roles**

- **FR-016**: Every account MUST have the USER role. ADMIN can be given only by the setup command or an existing admin.
- **FR-017**: The server MUST check the required role on every protected request.
- **FR-018**: Admins MUST be able to search the user list and give or remove the ADMIN role.
- **FR-019**: The system MUST record every role change with who, whom, when, and the old and new role.
- **FR-020**: At least one admin MUST always remain.

**Profile and privacy**

- **FR-021**: Players MUST be able to change their display name, language and password, and connect or remove Google.
- **FR-022**: Players MUST always keep at least one login method.
- **FR-023**: Players MUST be able to delete their account after proving their identity again. Personal data is removed immediately, and from backups within 30 days.
- **FR-024**: The privacy policy and terms MUST be readable without an account.
- **FR-025**: All pages, emails and error messages MUST come from translation files and use the player's language, with English as the first and default language.
- **FR-026**: Pages and emails MUST show the configured product name, domain and support address.

### Key Entities

- **Account**: email address, display name, language, state, and the date the terms were accepted.
- **Login method**: a password or a connected Google account. An account has one or more.
- **Role**: USER or ADMIN.
- **Session**: one logged-in browser, with its start and last activity.
- **Email link**: a single-use link for confirmation or password reset, with an expiry time.
- **Audit entry**: one recorded role change.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: At least 4 out of 5 test users sign up, confirm and log in without help in under 3 minutes.
- **SC-002**: A returning player with Google logs in within 15 seconds.
- **SC-003**: 95% of login attempts get an answer within 1 second with 50 players logging in at the same time.
- **SC-004**: 95% of emails are handed to the mail provider within 30 seconds.
- **SC-005**: Automated tests show that every admin action is refused for visitors and normal players.
- **SC-006**: Sign-up, login and reset give the same message and status for known and unknown addresses.
- **SC-007**: All account pages can be used with a keyboard alone and have no automatically detected WCAG 2.2 AA errors.
- **SC-008**: A security review finds no open high or critical problems before merge.

## Assumptions

- The age limit of 16, the password length, the lock times and the session length are proposals to confirm before planning.
- Driving will need an account and a chosen driver. Visitors can read public pages without one.
- The web app is the only client for now. Login for mobile apps is added later.
- The privacy policy and terms start as drafts and need a legal check before public launch.
- Deleting saved laps, telemetry and race results is defined in the features that add them.

## Out of Scope

- Facebook and other social logins
- Two-step login and passkeys
- Changing the email address
- Profile pictures and public profile pages
- Blocking users and the rest of the admin area (004)
