# Feature Specification: Accounts

**Project**: Lights Out

**Feature Branch**: `002-accounts`

**Created**: 2026-12-20

**Status**: Approved

**Input**: User description: "Authentication and authorization first: sign up and log in by email or Google, reset a password, USER and ADMIN roles, and a profile with language choice and account deletion."

## Clarifications

### Session 2026-12-25

- Q: When login is locked after 5 failed attempts, what should the person trying to log in see? → A: Failed attempts are counted for every address, with or without an account, and everyone sees the same message: too many attempts, wait 15 minutes or reset the password.
- Q: What should happen when someone signs up with an email address that already has an account, but that account was never confirmed? → A: The new sign-up replaces the unconfirmed one, with a new 7-day period and a new confirmation email. Older links stop working.
- Q: Should the player have to enter their password on the confirmation page, as well as pressing the button? → A: Yes, the password chosen at sign-up. Wrong passwords count towards the login lock.
- Q: What should happen when someone asks for a password reset for an account that isn't confirmed yet? → A: The email says that sign-up was not finished and links to the sign-up page. It has no reset link, and the account does not change. This replaces an earlier answer, where a reset also confirmed the account: a stranger may have signed up with the address, and the owner would have kept the stranger's display name and terms acceptance.
- Q: May sign-up show that an unconfirmed account exists to someone who enters both its email address and its display name? → A: Yes. This is accepted, because it needs both values and works for at most 7 days. Otherwise, a player could not sign up again with the same display name.
- Q: How many sign-up, login and email requests should be allowed before the system tells someone to wait? → A: Per connection (IP address), 30 login attempts per 15 minutes, 10 sign-ups per hour and 10 email requests per hour. At most 3 emails per hour go to one address. The numbers can be changed in settings.
- Q: Should password reset emails share the limit of 3 per hour with the other emails to one address? → A: No, they have their own limit of 3 per hour, so that sign-ups by a stranger cannot block a reset.
- Q: Which characters may a display name contain? → A: Letters A-Z, digits, and single hyphens or underscores between them. No spaces.
- Q: What should be stored when a visitor accepts the terms and privacy policy at sign-up? → A: The date and the version of each document.
- Q: When should a session end if the player did not select "Stay logged in" but leaves the browser open? → A: After 24 hours without activity.
- Q: Which account security events should the system record, and for how long? → A: Sign-up, confirmation, login, failed login, lock, logout, password reset and reached limits, with time and IP address, for 90 days.

### Session 2026-12-26

- Q: Which characters may a password contain? → A: The letters A-Z and a-z, digits, spaces and the special characters of an English keyboard, such as `@`. Other letters, such as "é" or "ж", are refused, because devices can store the same letter in different ways and the right password could then fail.
- Q: A stranger can sign up with someone's email address and a new display name, and then try that name with another address. It is taken only if the first address had no confirmed account. Should this be closed? → A: Yes. Signing up with the address of a confirmed account also reserves the display name, for as long as an unconfirmed account would keep it.
- Q: A stranger can also sign up with someone's address and then log in with the password they chose. "Please confirm your address" appears only if the address had no confirmed account. How should login behave? → A: Every failed login gets the same message, which says that the details are wrong or the address is not confirmed yet, with a way to get a new confirmation email.
- Q: Sign-ups and requests for a new confirmation link share one limit of 3 emails per hour to one address. Such requests count only for unconfirmed accounts, so a stranger could use the limit to see whether an address has an account. Should sign-ups get a limit of their own? → A: Yes, also 3 emails per hour, so that one address can get up to 6 of these emails per hour.

### Session 2026-12-27

- Q: Should a sign-up with the address of a confirmed account be recorded, although no account is created? → A: No. Only a sign-up that creates or replaces an account is recorded. A reached limit is recorded as before.
- Q: What counts as activity of a session? → A: Opening or using a page that needs a login, such as the account page. Public pages do not count, so that they stay fast and work without the API.
- Q: Where does a player go after logging in without coming from another page? → A: To the account page, which shows that the login worked.

### Session 2026-12-28

- Q: Must every page show the domain? → A: No. Every page shows the product name and the support address. The domain stands in the emails, the terms and the privacy policy, and the browser shows it in the address.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Sign up by email (Priority: P1)

A visitor creates an account with an email address, password and display name, then confirms the email address through a link and that password.

**Why this priority**: Every other part of this feature needs an account with a confirmed owner.

**Independent Test**: Sign up with a new address, open the link in the received email, enter the password and see the account confirmed.

**Acceptance Scenarios**:

1. **Given** a visitor with a new email address, **When** they submit valid details, **Then** the account is created as unconfirmed and a confirmation email is sent.
2. **Given** an unconfirmed account, **When** the player opens a valid confirmation link, enters the password chosen at sign-up and confirms, **Then** the account is confirmed and they can log in.
3. **Given** an email address that already has a confirmed account, **When** someone signs up with it, **Then** they see the same message as for a new address, the account does not change, and the owner is told by email.
4. **Given** an expired or used link, **When** the player opens it, **Then** they see why it failed and can ask for a new one.
5. **Given** invalid details, **When** the form is submitted, **Then** each problem is shown next to its field and nothing already typed is lost, except the password.
6. **Given** an email address with an unconfirmed account, **When** someone signs up with it again, **Then** they see the same message as for a new address, the new details replace the old ones, a new confirmation email is sent, and older links stop working.
7. **Given** a valid confirmation link, **When** a wrong password is entered, **Then** the account stays unconfirmed, the link still works, the attempt counts towards the login lock, and the page explains that signing up again sets a new password.

---

### User Story 2 - Log in and out (Priority: P1)

A player with a confirmed account logs in, stays logged in between visits if they choose to, and can log out. A simple account page shows their display name and email address.

**Why this priority**: Without it, an account has no use.

**Independent Test**: Log in with a confirmed account, open the account page, reload it, log out and check that it is no longer available.

**Acceptance Scenarios**:

1. **Given** a confirmed account, **When** the player enters the right details, **Then** they are logged in and returned to the page they came from, or to the account page if there is none.
2. **Given** wrong details, **When** the player tries to log in, **Then** one general message appears that does not say whether the email address exists.
3. **Given** the right password for an unconfirmed account, **When** the player logs in, **Then** they see the same message as for wrong details. It also names an unconfirmed address as a possible reason and offers a new confirmation email.
4. **Given** "Stay logged in" is selected, **When** the player reopens the browser, **Then** they are still logged in.
5. **Given** a logged-in player, **When** they log out, **Then** that session stops working immediately, including in other tabs.
6. **Given** a visitor who is not logged in, **When** they open the account page, **Then** they are sent to log in and then returned to it.
7. **Given** 5 failed logins within 15 minutes for any email address, with or without an account, **When** someone tries to log in with it again, **Then** they are refused, even with the right password, and told to wait 15 minutes or reset the password.
8. **Given** a player who did not select "Stay logged in", **When** they return to an open browser after 24 hours without activity, **Then** they have to log in again.

---

### User Story 3 - Reset a password (Priority: P2)

A player who forgot their password receives a link by email and sets a new one.

**Why this priority**: Players will forget passwords, and without this they lose their account.

**Independent Test**: Ask for a reset, set a new password through the link and log in with it.

**Acceptance Scenarios**:

1. **Given** any email address, **When** a reset is requested, **Then** the same message is shown whether or not an account exists.
2. **Given** a valid reset link, **When** a new password is set, **Then** the old password stops working and all existing sessions end.
3. **Given** a completed reset, **When** it finishes, **Then** the player is told by email that their password changed.
4. **Given** an unconfirmed account, **When** a reset is requested, **Then** the usual message is shown, the email says that sign-up was not finished and links to the sign-up page instead of a reset, and the account and its confirmation link do not change.

### Edge Cases

- The email cannot be sent: the account is kept, and the player can ask for the email again. A link from an earlier email keeps working, unless a new sign-up replaced it.
- Several confirmation or reset emails are requested: only the newest link works.
- An email program opens links automatically: a link alone does not complete the action, and the player must submit a form with a password: the current one to confirm, or a new one to reset.
- Two people choose the same display name at the same moment: only one succeeds, and the other sees a clear message.
- Too many emails are requested for one address: the usual message appears, no email is sent, and the newest link already sent keeps working. Too many sign-ups with an address do not stop its password reset emails.
- Email addresses differ only in upper and lower case: they count as the same address.
- A login return address points to another website: it is ignored, and the player goes to the home page.
- Another website tries to show the login page inside its own page: the browser refuses.
- A script that the app did not allow gets into a page: the browser does not run it.

## Account States

```mermaid
stateDiagram-v2
  [*] --> Unconfirmed: Sign up by email
  Unconfirmed --> Unconfirmed: Sign up again with the same address
  Unconfirmed --> Confirmed: Confirm email
  Unconfirmed --> [*]: 7 days without confirmation
  Confirmed --> Locked: 5 failed logins in 15 minutes
  Locked --> Confirmed: 15 minutes pass or password reset
```

## Requirements *(mandatory)*

### Functional Requirements

**Sign-up and confirmation**

- **FR-001**: Visitors MUST be able to sign up with an email address, password and display name.
- **FR-002**: Passwords MUST have 12 to 128 characters and MUST NOT be on a list of common passwords. They MUST contain only the letters A-Z in upper or lower case, digits, spaces and the special characters of an English keyboard, such as `@`. No kind of character is required.
- **FR-003**: Display names MUST have 3 to 20 characters and be unique, ignoring upper and lower case. They MUST contain only the letters A-Z in upper or lower case, digits, and single hyphens or underscores between them. Spaces are not allowed.
- **FR-004**: Email accounts MUST be confirmed before the first login. Confirming through a confirmation link MUST also need the account's password. Wrong passwords count as failed attempts under FR-009, and the lock also applies to confirming.
- **FR-005**: Confirmation links MUST work once and expire after 24 hours. Unconfirmed accounts are deleted 7 days after the latest sign-up. A new sign-up with the same email address MUST replace the password, display name and terms acceptance of an unconfirmed account.
- **FR-006**: Visitors MUST accept the terms and privacy policy, and confirm that they are at least 16, before an account is created. The date and the accepted version of each document MUST be stored.

**Login and sessions**

- **FR-007**: Players MUST be able to log in with their email address and password, and log out.
- **FR-008**: A session MUST end when the browser closes or after 24 hours without activity. If "Stay logged in" was selected, it MUST instead end after 14 days without activity. Activity is a request that needs a login. Public pages do not count. Some browsers keep the session when they reopen earlier tabs. For them, the limit of 24 hours applies.
- **FR-009**: The system MUST lock password login for an email address for 15 minutes after 5 failed attempts within 15 minutes. This applies in the same way, with the same message, to addresses without an account. Password reset keeps working.
- **FR-010**: The system MUST limit repeated requests. The numbers MUST be adjustable in settings, with these defaults:
  - from one connection (IP address): 30 login attempts per 15 minutes, 10 sign-ups per hour, and 10 requests per hour for a confirmation or reset email. Entering the password to confirm an email address counts as a login attempt. Over the limit, the person is told when to try again.
  - to one email address: 3 emails per hour after password reset requests, separately 3 emails per hour after sign-ups, and separately 3 emails per hour after requests for a new confirmation link. Every sign-up that passes the other checks counts, whether or not the address has an account. Other requests that lead to no email, because there is no matching account, do not count. Over a limit, the usual message appears, but no email is sent, no account data changes and earlier links keep working. The notice that a password changed is always sent and does not count.
- **FR-011**: Sign-up, login and reset messages MUST NOT reveal whether an email address has an account. One exception is accepted: signing up with both the email address and the display name of the same unconfirmed account succeeds, although the name is taken for everyone else. In particular:
  - Signing up with the address of a confirmed account does not change the account, but reserves the new display name in the same way and for the same time as an unconfirmed account would: until 7 days after the latest sign-up with that address, or until a new sign-up with it uses another name.
  - A login with the right password for an unconfirmed account is a failed attempt like any other, with the same message, and counts under FR-009.
- **FR-012**: Page scripts MUST NOT be able to read login credentials or session keys.

**Password reset**

- **FR-013**: Reset links MUST work once and expire after 1 hour. A reset ends all sessions. Only confirmed accounts get a reset link. For an unconfirmed account, the email MUST instead say that sign-up was not finished and link to the sign-up page.

**Access and privacy**

- **FR-014**: The server MUST check on every private request that the player is logged in, and MUST return only that player's own account data.
- **FR-015**: Logged-in players MUST be able to open an account page that shows their display name and email address.
- **FR-016**: The privacy policy and terms MUST be readable without an account.
- **FR-017**: All pages, emails and error messages MUST come from translation files and use the player's language, with English as the first and default language.
- **FR-018**: Every page MUST show the configured product name and support address. Emails, the terms and the privacy policy MUST also show the configured domain.

**Browser protection**

- **FR-019**: Every page of the web app, including error pages, MUST tell the browser to:
  - run only scripts that the app itself allows
  - refuse to show the page inside another website
  - not guess file types
  - not send full page addresses to other websites, so that email links stay private
  - refuse device features the app does not use, such as the camera and location, except game controllers, which driving will need
  - use only encrypted connections, when the app is served over HTTPS

**Security records**

- **FR-020**: The system MUST record each sign-up, confirmation, login, failed login, lock, logout, password reset and reached limit, with its time and IP address. A sign-up is recorded when it creates or replaces an account, so not when the address already has a confirmed one. Repeated refusals by the same limit are recorded once for each period of that limit, and login attempts during a lock are covered by the record of the lock. Records MUST NOT contain passwords, email links or session keys, and MUST be deleted after 90 days.

### Key Entities

- **Account**: email address, password, display name, language, state, and the date and versions of the accepted terms and privacy policy.
- **Session**: one logged-in browser, with its start and last activity.
- **Email link**: a single-use link for confirmation or password reset, with an expiry time.
- **Security record**: one account security event, with its type, time and IP address, and the account if there is one.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: At least 4 out of 5 test users sign up, confirm and log in without help in under 3 minutes.
- **SC-002**: 95% of login attempts get an answer within 1 second with 50 players logging in at the same time from different connections.
- **SC-003**: 95% of emails are handed to the mail provider within 30 seconds.
- **SC-004**: Sign-up, login and reset give the same message and status for known and unknown addresses, including while login is locked.
- **SC-005**: All account pages can be used with a keyboard alone and have no automatically detected WCAG 2.2 AA errors.
- **SC-006**: A security review finds no open high or critical problems before merge.
- **SC-007**: Automated tests show that every type of page, including error pages, has the protections of FR-019, and that the app works without any blocked content of its own.

## Assumptions

- Google login was in the original description. It was dropped for now on 2026-12-25 and moved to "Later" in the roadmap.
- Roles moved to 004 (Admin), and profile changes and account deletion to 003, on 2026-12-25, to keep this feature small.
- The age limit of 16, the password length, the lock times and the session length were confirmed on 2026-12-25.
- Asking players to accept a new version of the terms or privacy policy is left for a later feature.
- Sign-up is not opened to the public before 003 adds account deletion.
- Driving will need an account and a chosen driver. Visitors can read public pages without one.
- The web app is the only client for now. Login for mobile apps is added later.
- The privacy policy and terms start as drafts and need a legal check before public launch.

## Out of Scope

- Google, Facebook and other social logins
- Two-step login and passkeys
- Changing the display name, language, password or email address of an account, except through a password reset
- Deleting a confirmed account (003)
- The ADMIN role, the user list and the rest of the admin area (004)
- Profile pictures and public profile pages
