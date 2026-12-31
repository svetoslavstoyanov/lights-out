# Feature Specification: Profile and Account Deletion

**Project**: Lights Out

**Feature Branch**: `003-profile-account-deletion`

**Created**: 2026-12-28

**Status**: Approved

**Input**: User description: "A logged-in player can change their display name, language and password, and delete their account. Start from the first drafts of these stories in the 002 spec at commit 92942a2. Changing the email address is out of scope."

## Clarifications

### Session 2026-12-28

- Q: Should the language choice be built now, although English is the only language? → A: No, it waits for the second language.
- Q: What happens to the security records of a deleted account? → A: They are kept until their 90 days end, no longer linked to the account.
- Q: How often should a player be able to change their display name? → A: There is no waiting period, only the limit of 10 attempts per hour.
- Q: If the database is restored from a backup, how are accounts deleted after that backup kept deleted? → A: A list of deleted account IDs and deletion times is kept for 30 days, apart from the database backups. After a restore, these accounts are deleted again before players can use the game.
- Q: After a deletion, are earlier failed logins and email limits for the address cleared? → A: Failed logins are cleared. Email limits stay until they expire.
- Q: What happens to emails of the account that already wait to be sent at deletion? → A: They may keep the address in memory until they are done, usually within a minute.
- Q: What happens at deletion to a display name held because someone signed up again with the account's email address? → A: It is released at once.
- Q: If wrong passwords during a password change or deletion start the lock, what happens to the session? → A: The player stays logged in, sees that there were too many attempts, and can wait 15 minutes or reset the password.
- Q: What happens if a password reset finishes just before a deletion that was sent with the old password? → A: The deletion is refused as a wrong password. The reset may mean that the owner is taking the account back.
- Q: May a login attempt during or just after a deletion leave its count for the address? → A: Yes. It is kept as for any address without an account, as a hash, until the hourly cleanup removes it, within about 75 minutes.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Delete an account (Priority: P1)

A player permanently deletes their account and personal data.

**Why this priority**: Players have a right to it, and sign-up cannot open to the public without it.

**Independent Test**: Delete an account, then check that login fails and that the email address and display name can be used for a new sign-up.

**Acceptance Scenarios**:

1. **Given** a logged-in player, **When** they ask to delete the account, **Then** they see what will be removed, that it cannot be undone, and are asked for their password.
2. **Given** the right password, **When** the player confirms, **Then** the account is deleted, every session ends, the player sees that it is done, on a page that needs no login, and a final email is sent.
3. **Given** a wrong password, **When** the player confirms, **Then** nothing is deleted and the attempt counts towards the login lock.
4. **Given** a deleted account, **When** someone uses its old password, session or email links, **Then** none of them work.
5. **Given** a deleted account, **When** someone signs up with its email address or display name, **Then** it works as for one that was never used, except that email limits already counted for the address still apply until they expire.

---

### User Story 2 - Change a password (Priority: P2)

A logged-in player sets a new password, for example because someone else may know the old one.

**Why this priority**: It protects the account. The password reset from 002 already covers the most urgent case.

**Independent Test**: Change the password, log out, and check that only the new one works.

**Acceptance Scenarios**:

1. **Given** a logged-in player, **When** they enter their current password and a valid new one, **Then** the password changes, this session stays with the same "Stay logged in" choice, all other sessions end and the player is told by email.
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
- The account is deleted in one tab: the next private action in another tab, including a second confirmation of the deletion, asks for a login.
- A login, logout, password reset or account change happens at the same moment as the deletion: the deletion still completes, and nothing of the account stays behind. There are two exceptions. If a password reset or change finishes first, the old password is wrong and the deletion is refused. A login attempt at this moment is counted as for an address without an account.
- The deletion fails part way: nothing is deleted, and the player is told to try again.
- A new password is the same as the current one: it is accepted.
- The password changes while a reset link is unused: the link stops working.
- The login lock is active, also when someone else caused it: password change and deletion are refused until it ends or a password reset ends it. It is accepted that a stranger who keeps causing the lock can delay both.
- The final email or the password notice cannot be sent: the deletion or change still counts. Sending is tried again as for other emails of 002, and the address of a deleted account is kept no longer than that needs.

## Requirements *(mandatory)*

### Functional Requirements

**Access**

- **FR-001**: Only a logged-in player MUST be able to change or delete an account, and only their own. Requests that another website makes through the player's browser MUST be refused.
- **FR-002**: Password change and deletion MUST require the current password. Wrong passwords count as failed attempts under the login lock of 002, and the lock applies to both actions. A lock does not end the player's session. A right password clears the failed attempts, as a login does. Each password entry also counts as a login attempt for the connection limit of 002 (FR-010). While a lock lasts, the player is told that there were too many attempts, and to wait 15 minutes or reset the password.

**Profile**

- **FR-003**: The account page MUST let the player change their display name and password.
- **FR-004**: A new display name MUST follow the rules of 002 (FR-003) and be unique, ignoring upper and lower case. Names reserved under 002 (FR-011) count as taken, except the one reserved through the player's own address. The new name is shown on every page and email that shows a display name. The old name becomes free at once.
- **FR-005**: A new password MUST follow the rules of 002 (FR-002). A change ends all other sessions, makes unused reset links stop working and sends the player a notice. The notice MUST say what to do if the player did not make the change: reset the password.

**Deletion**

- **FR-006**: Before deletion, the player MUST see what will be removed and that it cannot be undone.
- **FR-007**: Deletion MUST remove the account and its personal data at once, end all sessions, make all its email links stop working and send a final email, which names the support address in case the player did not ask for the deletion. Personal data means the email address, display name, password hash, language, accepted terms, sessions, email links, waiting emails, failed logins and held names. The only exceptions are in FR-008, in FR-009 and for waiting emails: an email that already waits to be sent MAY keep the address in memory until it is done, usually within a minute. A deletion MUST either complete fully or change nothing. The data MUST be gone from backups within 30 days. For 30 days, the system MUST keep the deleted account's ID and deletion time apart from the database backups. After a restore from a backup, the accounts on this list MUST be deleted again before players can use the game.
- **FR-008**: The email address and display name of a deleted account MUST be free for a new sign-up. Deletion MUST clear the failed logins counted for the address. Later login attempts are counted as for any address without an account. The limits of 002 (FR-010) on emails to one address are the one exception: they stay until they expire, so that repeated sign-up and deletion cannot send unlimited emails. A display name held through the address under 002 (FR-011) MUST be released at once.
- **FR-009**: Security records of a deleted account MUST be kept until their 90 days end, and MUST then be deleted. After the deletion, nothing but the IP address may link them to a person.

**Records, limits and texts**

- **FR-010**: The system MUST record each display name change, password change and account deletion, with its time and IP address, as 002 (FR-020) does. Records MUST NOT contain passwords or display names. Wrong passwords, started locks and reached limits on these actions are recorded as in 002 (FR-020).
- **FR-011**: Repeated display name changes MUST be limited, with an adjustable default of 10 attempts per hour for each account. Over the limit, the player is told when to try again. Every submitted change counts, also one that is refused. There is no waiting period between changes.
- **FR-012**: The privacy policy MUST say what deletion removes, what is kept and for how long, including security records with IP addresses, backups and the list of deleted accounts. The changed policy gets a new version.
- **FR-013**: The rules of 002 for translated texts (FR-017) and browser protection (FR-019) MUST apply to every new page, email and message.
- **FR-014**: The password notice and the final email MUST NOT be held back by, or count towards, the email limits of 002.

### Key Entities

- **Account**: from 002. The player can now change its display name and password, and delete it.
- **Security record**: from 002, with the new event types of FR-010.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: At least 4 out of 5 test users change their display name and password, and delete their account, without help, in under 2 minutes for each task.
- **SC-002**: After a deletion, and once the final email and the emails that already waited are done, automated tests find none of the account's email address, password hash or display name in the database, the waiting emails or the logs. Backups are covered by FR-007.
- **SC-003**: Automated tests show that every change and deletion is refused without a valid session, from another website, and for any account but the player's own.
- **SC-004**: The account pages can be used with a keyboard alone and have no automatically detected WCAG 2.2 AA errors.
- **SC-005**: A security review finds no open high or critical problems before merge.

## Assumptions

- Deletion happens at once, with no waiting period in which it can be undone.
- Display names are not yet shown to other players, so a freed name needs no waiting period.
- Deleting saved laps, telemetry and race results is defined in the features that add them.
- Stopping the deletion of the last admin is defined in 004, which adds the role.
- The deployment spec sets up backups that meet the 30 days of FR-007, stores the list of deleted accounts apart from them and applies it during a restore. It is done before the first real player signs up.
- As in 002, existing players are not asked to accept a new version of the privacy policy.
- The privacy policy stays a draft until the legal check before public launch.

## Out of Scope

- A language choice, which comes with the second language, although the description asks for it
- Changing the email address
- Google and other social logins, and connecting or removing login methods
- Two-step login and passkeys
- Profile pictures and public profile pages
- Downloading a copy of personal data
- Roles and the admin area (004)
