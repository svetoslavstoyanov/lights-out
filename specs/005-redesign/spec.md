# Feature Specification: Redesign

**Feature Branch**: `005-redesign`

**Created**: 2027-01-02

**Status**: Approved

**Input**: User description: "Give the existing web app the look of a racing game, following the boards in Penpot. Dark only, light mode is removed. The Account link in the header is shown only to logged-in players, through a check by the server. Emails stay plain text. Styled emails, a video and game content on the home page are out of scope, and so is everything in 3D."

## Design

The approved boards are in the Penpot file `lights-out`. They show how each page looks, and this spec says what must be true of it. Where they disagree, this spec wins.

| Penpot page | Shows |
|---|---|
| Proposal - racing style | Log in |
| Redesign - components | Fields, buttons, links, messages, header, footer, titles, cards, lists, tab icon (version A) |
| Redesign - sign-up and password | Sign up, check your email, confirm email, new link, forgot and reset password |
| Redesign - account | Account, display name, password, delete account, account deleted |
| Redesign - legal, status and errors | Terms, privacy, home, status, page not found, unexpected error, no connection |

The page "Redesign - emails (proposal, HTML)" is not part of this feature.

## Clarifications

### Session 2027-01-02

- Q: When does the header check again whether the visitor is logged in? → A: On every page the visitor opens, including moving between pages inside the app.
- Q: Where is a logged-out visitor of an account page sent? → A: To the log-in page, as today, and back to the page after logging in. Not to the home page.
- Q: Does the header show "Log in" on the log-in page itself? → A: Yes. It shows on every page for a visitor who is not logged in.
- Q: How long may a page wait for the login check? → A: Not at all. The page appears at once, and the header link appears when the answer arrives.
- Q: May the header show an old link while the new answer is on its way? → A: Yes, briefly. Not after logging in, logging out or deleting the account: then the new link appears with the next page.
- Q: May a late link move the page? → A: No. The header keeps room for it from the start.
- Q: Which fonts are used? → A: Roboto Condensed for titles, buttons and labels, and Inter for body text, chosen after seeing story 1. They replace the Barlow fonts that the boards show.
- Q: Does the header check again after "Try again" on the no-connection page? → A: Yes, when the wanted page appears.
- Q: May the new link appear a moment before the next page, after logging in, out or deleting? → A: Yes. It must be there no later than the page.
- Q: Does the plain fallback error page have the header link? → A: No. It has no header.
- Q: Do the error pages have an icon, although their boards show none? → A: Yes. The unknown address, the unexpected error and no connection each have one with their words, and the boards get them too.
- Q: Which error pages show a reference for support? → A: Those that show one today, the unexpected error. The unknown address and no connection show none, although a board does (FR-009, and the spec wins over a board).

## User Scenarios & Testing *(mandatory)*

### User Story 1 - A racing look from the first visit (Priority: P1)

A visitor opens Lights Out, signs up and logs in, and sees at once that this is a racing game and not a standard website.

**Why this priority**: these are the first pages a player sees. The story also brings the shared look (colours, fonts, header, footer, fields, buttons and messages) that every other page uses.

**Independent Test**: sign up, confirm the email address, log in and reset a password on a large and a small screen, and compare each page with its board.

**Acceptance Scenarios**:

1. **Given** a device set to light mode, **When** a visitor opens any page, **Then** it has the dark racing look, the same as on a device set to dark mode.
2. **Given** a wide screen, **When** a visitor opens the log-in, sign-up, forgot-password or reset-password page, **Then** it has two parts as on its board: one with the start lights and the line "Practice. Qualify. Race.", and one with the form.
3. **Given** a screen of any width, **When** a visitor opens any page, **Then** the header shows the product name, small start lights and the line "Practice. Qualify. Race." On a wide page with two parts, the part with the start lights shows them instead of the header.
4. **Given** a form with mistakes, **When** it is sent, **Then** each error has a "!" icon and bold, underlined text, and a link inside an error can be told apart from the error's own text.
5. **Given** a player who knew the app before, **When** they sign up, log in or reset a password, **Then** the steps, rules and messages are the same as before.

---

### User Story 2 - The same look on every other page (Priority: P2)

A player manages their account, reads the terms or the status, or lands on an error page, and it all belongs to the same game.

**Why this priority**: a mix of old and new pages looks broken, but these pages are visited less often than the first ones.

**Independent Test**: open the home, account, legal, status and error pages on a large and a small screen, and compare each with its board.

**Acceptance Scenarios**:

1. **Given** a logged-in player, **When** they open the account page and the pages to change the name, change the password and delete the account, **Then** each matches its board and works as before.
2. **Given** any visitor, **When** they open the home page, the terms, the privacy policy or the status page, **Then** each matches its board and its text is the same as before.
3. **Given** the database or the whole service does not answer, **When** a visitor opens the status page, **Then** the state is told by an icon and words, not only by colour.
4. **Given** an unknown address, an unexpected error or no connection, **When** the error page is shown, **Then** it matches its board, and the reference for support is easy to read and copy.

---

### User Story 3 - The header knows who is logged in (Priority: P3)

A logged-in player finds "Account" in the header. A visitor who is not logged in finds "Log in" there.

**Why this priority**: it is the only change of behaviour. The new look is complete without it.

**Independent Test**: open the same public page logged out, logged in, and after the session has ended, and look at the header.

**Acceptance Scenarios**:

1. **Given** a logged-in player, **When** they open any page, **Then** the header shows "Account".
2. **Given** a visitor who is not logged in, **When** they open any page, **Then** the header shows "Log in" instead, which leads to the log-in page.
3. **Given** a player who logs in, logs out or deletes the account, **When** the next page appears, **Then** the header is already right, without loading the page again by hand.
4. **Given** the check for a login is slow or fails, **When** a page opens, **Then** the page appears and works as usual. The header gets its link when the answer arrives, and has neither link if the check fails.
5. **Given** a player who opens only public pages, **When** their time without activity reaches the limit, **Then** the session ends as it does today. The check has not kept it alive.

### Edge Cases

- The session ends while a page with "Account" is open: following the link leads to the log-in page, as today.
- The check fails on the home page: the header shows no way to log in until a later check works. This is accepted.
- The browser shows an earlier page again with its back button after a log-out: no private data appears. An outdated "Account" link may appear until the header has checked again, and leads to the log-in page.
- A title, product name or email address is too long for one line: it wraps, and nothing is cut off or overlaps.
- The window is 320 pixels wide or the text is enlarged to 200%: everything stays readable and usable, without scrolling sideways.
- The fonts do not load: pages stay readable and usable with a font of the device.
- The device replaces all colours with its own (high contrast): fields, buttons, errors and the focus can still be recognised.

## Requirements *(mandatory)*

### Functional Requirements

**Look**

- **FR-001**: Every page of the web app, including its states for errors, waiting and success, MUST follow its board.
- **FR-002**: The app MUST have one dark look for everyone, whatever the device prefers. Light mode is removed, also from the project's design values, checks and instructions. Parts that the browser draws itself, such as scroll bars and filled-in fields, MUST be dark too.
- **FR-003**: An error MUST show a "!" icon and bold, underlined text. Messages for errors, warnings, success and information MUST differ by icon and words, not only by colour. The icons MUST be centred. The "!" with bold, underlined text is for errors of forms, on a field or for the whole form. Error pages and the status page follow their boards, with an icon and words.
- **FR-004**: The start lights, stripes and similar shapes are decoration. They do not move, MUST NOT carry information, and screen readers MUST NOT read them.
- **FR-005**: Titles and labels in capital letters MUST be written normally in the translation files. Only their display changes.
- **FR-006**: The browser tab MUST show the existing mark with four lights, in the new orange.
- **FR-007**: The look MUST use no name, logo, font or picture of real Formula 1, and no protected material of another game. The licences of the new fonts MUST be recorded and served to players as today. Fonts that are no longer used, and their licence texts, MUST be removed.
- **FR-008**: Pages MUST NOT load anything from another company, as the privacy policy promises.

**What stays the same**

- **FR-009**: Apart from FR-011 to FR-014, the redesign MUST NOT change what the app does: addresses, steps, rules, limits, sessions, security headers, and what is stored.
- **FR-010**: Existing texts MUST stay as they are. The line "Practice. Qualify. Race." is new, and "Log in" in the header uses the existing text. The terms and the privacy policy keep their version, so no player has to accept them again.

**Account link**

- **FR-011**: The header MUST show "Account" only when the server has confirmed that the visitor is logged in. The header MUST check this on every page the visitor opens, including moving between pages inside the app. This is a help for the player and not a protection: the account pages keep their own checks.
- **FR-012**: When the server has confirmed that the visitor is not logged in, the header MUST show "Log in" in the place of "Account", and never both. This includes the log-in page.
- **FR-013**: The check MUST NOT count as activity of the session, and MUST NOT change when it ends. It MUST NOT be counted towards any login limit.
- **FR-014**: No page may wait for the check. The page appears at once, and the link appears in the header when the answer arrives, without moving the rest of the page. On the first page there is neither link until then. Between pages, the link stays as it was until the new answer arrives, except after logging in, logging out or deleting the account: then the header MUST show the new link no later than the next page. The header MUST keep room for the link from the start, also where the link goes below the product name. If the check fails, the header has neither link. No page, including error pages and the status page, may fail because of it. An answer made for one visitor MUST NOT be shown to another.

**Accessibility**

- **FR-015**: Every page MUST meet WCAG 2.2 AA in the new look. This includes contrast, a visible keyboard focus on every control, and targets that are large enough.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Every page and state with a board has been compared with it on a large and a small screen, and the human has accepted each remaining difference.
- **SC-002**: The accessibility check of every page finds no problem, at 320 pixels and with text at 200% too. QA also checks by hand the use with only the keyboard, with the fonts blocked and with high contrast.
- **SC-003**: Every existing test of behaviour still passes. Only tests of the look, of light mode and of the header links are changed.
- **SC-004**: Every page stays within the existing download limits: 150 KB of scripts and 500 KB in total.
- **SC-005**: In a test with the time limit for inactivity, a session that only opens public pages ends at the same time as before.
- **SC-006**: No page shows the old colours, fonts or light mode.

## Assumptions

- The boards of logged-out pages show no "Log in" link in the header yet. It looks like the "Account" link on the other boards.
- The wide boards show no line "Practice. Qualify. Race." in the header yet. It looks like the one in the small header.
- The feature is small enough for one pull request, with an expected 25 to 35 tasks. If `tasks.md` has more than 40, a human decides about a split.
- The boards show only some sections of the terms and the privacy policy. All sections stay and get the same look.
- Boards exist at 1280 and 390 pixels. Sizes between them follow the same rules without their own boards.
- Some distances on the boards were estimated. Small differences in spacing are fine if the pages agree with each other.
- The old boards stay in Penpot until this feature is merged.
- Number 005 is called "Visual identity" in the [roadmap](../../docs/roadmap.md).

## Out of Scope

These are collected under "Later" in the roadmap:

- Styled emails. Emails stay plain text and do not change.
- A video and content about the game on the home page. It only gets the new look.
- Optimizing the fonts, so that players download less. We might do it later.

Also not part of this feature:

- Anything in 3D, the display while driving, and menus for features that do not exist yet
- Use without JavaScript, which the app no longer promises since feature 004
- A choice between looks or colours
- Animated lights, sounds and page transitions
