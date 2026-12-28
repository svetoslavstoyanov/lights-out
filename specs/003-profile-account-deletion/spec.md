# Feature Specification: Profile and Account Deletion

**Project**: Lights Out

**Feature Branch**: `003-profile-account-deletion`

**Created**: 2026-12-28

**Status**: Draft

**Input**: User description: "A logged-in player can change their display name, language and password, and delete their account. Start from the first drafts of these stories in the 002 spec at commit 92942a2. Changing the email address is out of scope."

## Clarifications

### Session 2026-12-28

- Q: Should the language choice be built now, although English is the only language? → A: No, it waits for the second language.
- Q: What happens to the security records of a deleted account? → A: They are kept until their 90 days end, no longer linked to the account.
- Q: How often should a player be able to change their display name? → A: There is no waiting period, only the limit of 10 attempts per hour.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Delete an account (Priority: P1)

A player permanently deletes their account and personal data.

**Why this priority**: Players have a right to it, and sign-up cannot open to the public without it.

**Independent Test**: Delete an account, then check that login fails and that the email address and display name can be used for a new sign-up.

**Acceptance Scenarios**:

1. **Given** a logged-in player, **When** they ask to delete the account, **Then** they see what will be removed, that it cannot be undone, and are asked for their password.
2. **Given** the right password, **When** the player confirms, **Then** the account is deleted, every session ends, the player sees that it is done and a final email is sent.
3. **Given** a wrong password, **When** the player confirms, **Then** nothing is deleted and the attempt counts towards the login lock.
4. **Given** a deleted account, **When** someone uses its old password, session or email links, **Then** none of them work.
5. **Given** a deleted account, **When** someone signs up with its email address or display name, **Then** it works as for one that was never used.

---

### User Story 2 - Change a password (Priority: P2)

A logged-in player sets a new password, for example because someone else may know the old one.

**Why this priority**: It protects the account. The password reset from 002 already covers the most urgent case.

**Independent Test**: Change the password, log out, and check that only the new one works.

**Acceptance Scenarios**:

1. **Given** a logged-in player, **When** they enter their current password and a valid new one, **Then** the password changes, this session stays, all other sessions end and the player is told by email.
2. **Given** a wrong current password, **When** the form is submitted, **Then** nothing changes and the attempt counts towards the login lock.
3. **Given** a new password that breaks the password rules, **When** the form is submitted, **Then** the problem is shown next to its field and nothing changes.

---

### User Story 3 - Change a display name (Priority: P2)

A logged-in player changes the name the game shows for them.

**Why this priority**: Useful, but not needed to start playing.

**Independent Test**: Change the name, log out, log in again and check that the new name is shown.

**Acceptance Scenarios**:

1. **Given** a logged-in player, **When** they change their display name to a free one, **Then** it is shown everywhere in place of the old one.
2. **Given** a name that another player has or that is reserved, **When** it is submitted, **Then** the name does not change and a clear message says that it is taken.
3. **Given** an invalid name, **When** it is submitted, **Then** the problem is shown next to the field and the typed value stays.
4. **Given** a changed name, **When** another person chooses the old one, **Then** it is free.

### Edge Cases

- Two people take the same display name at the same moment: only one succeeds, and the other sees a clear message.
- A player changes only the upper and lower case of their own name: it is accepted.
- The session ends while a form is open: nothing changes, and the player is asked to log in.
- The account is deleted in one tab: the next private action in another tab asks for a login.
- The password changes while a reset link is unused: the link stops working.
- The login lock is active, also when someone else caused it: password change and deletion are refused until it ends.
- The final email or the password notice cannot be sent: the deletion or change still counts.

## Requirements *(mandatory)*

### Functional Requirements

**Access**

- **FR-001**: Only a logged-in player MUST be able to change or delete an account, and only their own.
- **FR-002**: Password change and deletion MUST require the current password. Wrong passwords count as failed attempts under the login lock of 002, and the lock applies to both actions.

**Profile**

- **FR-003**: The account page MUST let the player change their display name and password.
- **FR-004**: A new display name MUST follow the rules of 002 (FR-003) and be unique, ignoring upper and lower case. Names reserved under 002 (FR-011) count as taken. The old name becomes free at once.
- **FR-005**: A new password MUST follow the rules of 002 (FR-002). A change ends all other sessions, makes unused reset links stop working and sends the player a notice.

**Deletion**

- **FR-006**: Before deletion, the player MUST see what will be removed and that it cannot be undone.
- **FR-007**: Deletion MUST remove the account and its personal data at once, end all sessions, make all its email links stop working and send a final email. The data MUST be gone from backups within 30 days.
- **FR-008**: The email address and display name of a deleted account MUST be free for a new sign-up.
- **FR-009**: Security records of a deleted account MUST be kept until their 90 days end, and MUST then be deleted. After the deletion, nothing but the IP address may link them to a person.

**Records, limits and texts**

- **FR-010**: The system MUST record each display name change, password change and account deletion, with its time and IP address, as 002 (FR-020) does. Records MUST NOT contain passwords.
- **FR-011**: Repeated display name changes MUST be limited, with an adjustable default of 10 attempts per hour for each account. Over the limit, the player is told when to try again. There is no waiting period between changes.
- **FR-012**: The privacy policy MUST say what deletion removes, what is kept and for how long.
- **FR-013**: The rules of 002 for translated texts (FR-017) and browser protection (FR-019) MUST apply to every new page, email and message.

### Key Entities

- **Account**: from 002. The player can now change its display name and password, and delete it.
- **Security record**: from 002, with the new event types of FR-010.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: At least 4 out of 5 test users change their display name and password, and delete their account, without help, in under 2 minutes for each task.
- **SC-002**: After a deletion, automated tests find none of the account's email address, password or display name in the stored data.
- **SC-003**: Automated tests show that every change and deletion is refused without a valid session.
- **SC-004**: The account pages can be used with a keyboard alone and have no automatically detected WCAG 2.2 AA errors.
- **SC-005**: A security review finds no open high or critical problems before merge.

## Assumptions

- Deletion happens at once, with no waiting period in which it can be undone.
- Display names are not yet shown to other players, so a freed name needs no waiting period.
- Deleting saved laps, telemetry and race results is defined in the features that add them.
- Stopping the deletion of the last admin is defined in 004, which adds the role.
- The deployment spec sets up backups that meet the 30 days of FR-007.
- The privacy policy stays a draft until the legal check before public launch.

## Out of Scope

- A language choice, which comes with the second language, although the description asks for it
- Changing the email address
- Google and other social logins, and connecting or removing login methods
- Two-step login and passkeys
- Profile pictures and public profile pages
- Downloading a copy of personal data
- Roles and the admin area (004)
