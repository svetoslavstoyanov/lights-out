# Feature Specification: Technical Cleanup

**Feature Branch**: `004-technical-cleanup`

**Created**: 2027-01-01

**Status**: Approved

**Input**: User description: "Technical cleanup, with no change in what a player sees. Keep only tests that make sense and remove everything about using the app without JavaScript. Make the pull request checks take under 10 minutes. Restructure the API into controllers, services, repositories and interfaces in feature folders, with FluentValidation. The visual identity is a separate later spec."

## Clarifications

### Session 2027-01-01

- Q: When a unit test and an API test check the same rule, which stays? → A: The API test. Unit tests cover only logic that an API test cannot reach or would be slow to cover.
- Q: Which security protections must keep their tests? → A: All of them, with one test each and no extra variants.
- Q: What if safe trimming does not halve the test code? → A: Half is a guide, not a gate. The rules decide what goes, and the real number is reported.
- Q: What if the checks still take over 10 minutes after all three stories? → A: The time of each job and the options are reported, and the human decides.
- Q: QA found two bugs in today's API. May the restructuring fix them, although FR-007 allows no change? → A: Yes, both. A request with an unknown charset answers 4xx instead of 500, and the check of an email link refuses every `purpose` that is not one of the two documented texts.
- Q: What happens to the web app's page tests, which run without a real browser? → A: Keep only what the browser tests do not cover, such as error messages and states that are hard to produce in a browser.

## User Scenarios & Testing *(mandatory)*

The people served here are the ones who build the project: the human and the agents. Players notice nothing.

### User Story 1 - Fast checks on a pull request (Priority: P1)

A builder pushes a change and learns in under 10 minutes whether it is good.

**Why this priority**: every later task, including the rest of this feature, waits for these checks.

**Independent Test**: push a change to a pull request and read how long the checks take.

**Acceptance Scenarios**:

1. **Given** a change to product code, **When** it is pushed to a pull request, **Then** all its checks finish in under 10 minutes.
2. **Given** a change to the project's own commands or workflow files, **When** it is pushed, **Then** the tests of those commands run as well, even if this takes longer.
3. **Given** the browser tests, **When** they are listed, **Then** none runs with JavaScript turned off.
4. **Given** a check that fails, **When** the builder opens the pull request, **Then** they see which one, as before.

---

### User Story 2 - A structured API (Priority: P2)

A builder, or a reader of this public example, finds all code of one feature in one place, in the same layers everywhere.

**Why this priority**: it is cheapest now, before admin, game data and racing add much more code.

**Independent Test**: run the existing API acceptance tests, unchanged, against the restructured API.

**Acceptance Scenarios**:

1. **Given** the restructured API, **When** the existing acceptance tests run without any change, **Then** all pass.
2. **Given** the restructured API, **When** its published description is compared with the one before, **Then** paths, requests, responses and error codes are the same. Only the validation limits may be missing from it.
3. **Given** code that reaches into another feature's inner parts or tables, **When** the checks run, **Then** they fail and name the rule that was broken.
4. **Given** a form in the browser, **When** a player enters a value the server would refuse for its length or format, **Then** the browser says so as it does today.

---

### User Story 3 - Only tests that earn their place (Priority: P3)

A builder changes behaviour and updates a few tests, not dozens.

**Why this priority**: it follows the restructuring, which needs the full set of acceptance tests as its safety net.

**Independent Test**: compare the remaining tests with the rules in FR-008 to FR-010 and the list of dropped cases.

**Acceptance Scenarios**:

1. **Given** the remaining tests, **When** a reviewer picks a rule of the product, **Then** one test checks it, not several at different levels.
2. **Given** a finished user story, **When** its browser tests are listed, **Then** they cover its main path and its main error.
3. **Given** a removed test case, **When** the human reads the list of dropped cases, **Then** the case is there with the spec it came from.
4. **Given** the next feature, **When** its tasks are written, **Then** the project rules ask for tests in the new, smaller way.

### Edge Cases

- A test to be removed is the only check of a security or data protection rule: it stays, or an equivalent check replaces it.
- A test removed with the no-JavaScript runs also checked a security redirect: the rule is checked another way.
- The checks still take more than 10 minutes after all three stories: nothing more is cut or moved without the human's decision. Security, secret and generated-code checks stay.

## Requirements *(mandatory)*

### Functional Requirements

**Checks**

- **FR-001**: The goal is that all checks of a pull request finish in under 10 minutes for a change to product code. If they do not, the human decides what happens.
- **FR-002**: Tests of the project's own commands and workflow MUST run when the files they cover change, and MUST be runnable by hand at any time.
- **FR-003**: The app is no longer required to work without JavaScript. The statements in features 002 and 003 that require it MUST be removed, and so MUST all tests that turn JavaScript off.
- **FR-004**: Passwords and other secrets MUST still never appear in a web address, also if a form is sent before the page's scripts have loaded. A page test checks that every form sends by POST.

**API structure**

- **FR-005**: The API MUST be organised by feature in one application. In each feature, controllers receive requests, services hold the rules, repositories reach the database, and they use each other through interfaces. Request rules are defined with FluentValidation.
- **FR-006**: A feature MUST use another feature only through its interfaces, and only the owning feature reads or changes its tables. Shared code holds technical matters only. Automatic tests MUST check these rules. A review checks what they cannot see: tables named only in SQL, constants copied from another feature, and `Program.cs`. Only services and repositories need interfaces.
- **FR-007**: The restructuring MUST NOT change behaviour, including status codes, headers and cookies, the order in which a request is checked and counted towards limits, answer times that hide whether an account exists, emails and log contents. It MUST NOT change stored data, error codes, security records, limits or the published API description. The exceptions are validation limits that the published description may no longer carry, log categories, which contain the namespace of a class, and two bugs that are fixed: an unknown charset answers `unsupported_media_type` instead of `internal_error`, and the check of an email link answers `bad_request` to an undocumented `purpose`. Actions that change several features at once, such as deleting an account, MUST still happen completely or not at all.

- **FR-013**: For now the browser MUST repeat the server's validation rules by hand. The server checks every request, whatever the browser does. The constitution's rule that request rules are defined once MUST be changed to match.

**Tests**

- **FR-014**: Behaviour that FR-007 protects and that no test covers MUST get one before the code moves.
- **FR-015**: Before a test of a security, data protection or permission rule is removed, the test that still covers the rule MUST be named.

- **FR-008**: Each product rule is tested once. API tests check what a caller of the API gets. Unit tests cover only logic that an API test cannot reach or would be slow to cover, such as time windows, limits and hashing.
- **FR-009**: The web app's page tests keep only what browser tests do not cover, such as error messages and states that are hard to produce in a browser. Browser tests cover the main path and the main error of each user story, and one accessibility check of each page.
- **FR-010**: Edge case tests may be removed, except for security, data protection and permission rules: access checks, sessions, the login lock and rate limits, not revealing whether an email address has an account (also through timing), no secrets in logs, web addresses or the repository, protection against requests from other websites, security headers and cookie settings, password storage and password rules, email links that expire and work once, security records, and the deletion of data. Each such protection keeps one test for each action it guards, without extra variants.
- **FR-011**: Each removed case MUST be listed with the spec it came from, so that a later spec can bring it back.
- **FR-012**: The constitution, the task template and the agents' instructions MUST describe the new way of testing. The human approves the constitution change.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: The checks of a pull request finish in under 10 minutes, down from about 26. This feature changes the scripts and workflow, so their tests run on its own pull request: they are left out of the measurement there, and the next pull request with only product code confirms it.
- **SC-002**: A player finds no difference in any page, message or email.
- **SC-003**: The lines of test code go down from about 41,000. Half is the aim, not a condition: FR-008 to FR-010 decide what is removed, and the real number is reported.
- **SC-004**: No security or data protection rule of features 001 to 003 is left without a test.

## Assumptions

- Accepted risk: a change to product code can break a test of the project's commands. It then shows only in a pull request into `main`, or in a full run by hand.
- Validation rules in the browser are written by hand until a later spec fetches or generates them from the server. Until then the two can drift apart, and a player then sees the server's error.
- The plan uses the current approach recommended by FluentValidation, and keeps ASP.NET Identity for accounts and sign-in.
- The browser tests may run as several jobs at once.

- The human decided the structure: feature folders in one application, so that a later split into separate services stays possible. The split itself is not part of this feature.
- "Edge case" does not include security, data protection or permissions. The human can widen this when reading the spec.
- Forms keep working without JavaScript where this costs nothing. Nothing is done to break it.
- Accessibility stays a goal (WCAG 2.2 AA). Only the number of accessibility tests goes down.
- The visual identity and the first deployment are separate specs.
- This feature takes number 004. Admin and the later features move down one number, or two once the visual identity has its own.
