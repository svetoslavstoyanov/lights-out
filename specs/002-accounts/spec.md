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

A player with a confirmed account logs in, stays logged in between visits if they choose to, and can log out. A simple account page shows their display name and email address.

**Why this priority**: Without it, an account has no use.

**Independent Test**: Log in with a confirmed account, open the account page, reload it, log out and check that it is no longer available.

**Acceptance Scenarios**:

1. **Given** a confirmed account, **When** the player enters the right details, **Then** they are logged in and returned to the page they came from.
2. **Given** wrong details, **When** the player tries to log in, **Then** one general message appears that does not say whether the email address exists.
3. **Given** the right password for an unconfirmed account, **When** the player logs in, **Then** access is refused and they can ask for a new confirmation email.
4. **Given** "Stay logged in" is selected, **When** the player reopens the browser, **Then** they are still logged in.
5. **Given** a logged-in player, **When** they log out, **Then** that session stops working immediately, including in other tabs.
6. **Given** a visitor who is not logged in, **When** they open the account page, **Then** they are sent to log in and then returned to it.

---

### User Story 3 - Reset a password (Priority: P2)

A player who forgot their password receives a link by email and sets a new one.

**Why this priority**: Players will forget passwords, and without this they lose their account.

**Independent Test**: Ask for a reset, set a new password through the link and log in with it.

**Acceptance Scenarios**:

1. **Given** any email address, **When** a reset is requested, **Then** the same message is shown whether or not an account exists.
2. **Given** a valid reset link, **When** a new password is set, **Then** the old password stops working and all existing sessions end.
3. **Given** a completed reset, **When** it finishes, **Then** the player is told by email that their password changed.

### Edge Cases

- The email cannot be sent: the account is kept, and the player can ask for the email again.
- Several confirmation or reset emails are requested: only the newest link works.
- An email program opens links automatically: a link alone does not complete the action, and the player must press a button.
- Two people choose the same display name at the same moment: only one succeeds, and the other sees a clear message.
- Email addresses differ only in upper and lower case: they count as the same address.
- A login return address points to another website: it is ignored, and the player goes to the home page.
- Another website tries to show the login page inside its own page: the browser refuses.
- A script that the app did not allow gets into a page: the browser does not run it.

## Account States

```mermaid
stateDiagram-v2
  [*] --> Unconfirmed: Sign up by email
  Unconfirmed --> Confirmed: Confirm email
  Unconfirmed --> [*]: 7 days without confirmation
  Confirmed --> Locked: 5 failed logins in 15 minutes
  Locked --> Confirmed: 15 minutes pass or password reset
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

- **FR-007**: Players MUST be able to log in with their email address and password, and log out.
- **FR-008**: A session MUST end when the browser closes, or after 14 days without activity if "Stay logged in" was selected.
- **FR-009**: The system MUST lock password login for 15 minutes after 5 failed attempts within 15 minutes. Password reset keeps working.
- **FR-010**: The system MUST limit repeated sign-up, login and email requests from one source.
- **FR-011**: Sign-up, login and reset messages MUST NOT reveal whether an email address has an account.
- **FR-012**: Page scripts MUST NOT be able to read login credentials or session keys.

**Password reset**

- **FR-013**: Reset links MUST work once and expire after 1 hour. A reset ends all sessions.

**Access and privacy**

- **FR-014**: The server MUST check on every private request that the player is logged in, and MUST return only that player's own account data.
- **FR-015**: Logged-in players MUST be able to open an account page that shows their display name and email address.
- **FR-016**: The privacy policy and terms MUST be readable without an account.
- **FR-017**: All pages, emails and error messages MUST come from translation files and use the player's language, with English as the first and default language.
- **FR-018**: Pages and emails MUST show the configured product name, domain and support address.

**Browser protection**

- **FR-019**: Every page of the web app, including error pages, MUST tell the browser to:
  - run only scripts that the app itself allows
  - refuse to show the page inside another website
  - not guess file types
  - not send full page addresses to other websites, so that email links stay private
  - refuse device features the app does not use, such as the camera and location
  - use only encrypted connections, when the app is served over HTTPS

### Key Entities

- **Account**: email address, password, display name, language, state, and the date the terms were accepted.
- **Session**: one logged-in browser, with its start and last activity.
- **Email link**: a single-use link for confirmation or password reset, with an expiry time.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: At least 4 out of 5 test users sign up, confirm and log in without help in under 3 minutes.
- **SC-002**: 95% of login attempts get an answer within 1 second with 50 players logging in at the same time.
- **SC-003**: 95% of emails are handed to the mail provider within 30 seconds.
- **SC-004**: Sign-up, login and reset give the same message and status for known and unknown addresses.
- **SC-005**: All account pages can be used with a keyboard alone and have no automatically detected WCAG 2.2 AA errors.
- **SC-006**: A security review finds no open high or critical problems before merge.
- **SC-007**: Automated tests show that every type of page, including error pages, has the protections of FR-019, and that the app works without any blocked content of its own.

## Assumptions

- Google login was in the original description. It was dropped for now on 2026-12-25 and moved to "Later" in the roadmap.
- Roles moved to 003 (Admin), and profile changes and account deletion to 017, on 2026-12-25, to keep this feature small.
- The age limit of 16, the password length, the lock times and the session length were confirmed on 2026-12-25.
- Sign-up is not opened to the public before 017 adds account deletion.
- Driving will need an account and a chosen driver. Visitors can read public pages without one.
- The web app is the only client for now. Login for mobile apps is added later.
- The privacy policy and terms start as drafts and need a legal check before public launch.

## Out of Scope

- Google, Facebook and other social logins
- Two-step login and passkeys
- Changing the display name, language, password or email address of an account, except through a password reset
- Deleting a confirmed account (017)
- The ADMIN role, the user list and the rest of the admin area (003)
- Profile pictures and public profile pages
