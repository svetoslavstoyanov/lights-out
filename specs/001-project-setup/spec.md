# Feature Specification: Project Setup

**Project**: Lights Out

**Feature Branch**: `001-project-setup`

**Created**: 2026-12-20

**Status**: Approved

**Input**: User description: "Set up the project first: the monorepo, backend, frontend, shared packages, database, tests, automatic checks and AI tooling, so that features can be built on top of it."

The users of this feature are the people and AI agents who build Lights Out. Technology choices are fixed in the constitution. Exact versions and commands belong in the plan.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Start the project (Priority: P1)

A developer downloads the repository and starts the web app, API, database and test mail server by following the README.

**Why this priority**: Nothing else can be built or checked until the project runs.

**Independent Test**: On a computer with only the listed tools installed, follow the README and open the running app.

**Acceptance Scenarios**:

1. **Given** a fresh copy and the required tools, **When** the developer follows the README, **Then** one command installs the dependencies and one command starts everything.
2. **Given** the running project, **When** the developer changes a page or an API endpoint, **Then** the change appears without restarting everything by hand.
3. **Given** a missing tool or setting, **When** the project starts, **Then** a clear message names what is missing.
4. **Given** a stopped project, **When** it is started again, **Then** the database content is still there, and a separate command can reset it.

---

### User Story 2 - See every part work together (Priority: P1)

A developer opens a status page that shows whether the API and database are working. The data travels through every layer that later features will use.

**Why this priority**: It proves the whole chain before login is built on top of it.

**Independent Test**: Open the status page, stop the database, and see the status change.

**Acceptance Scenarios**:

1. **Given** the running project, **When** the status page opens, **Then** it shows the state of the API and database and the version of the app.
2. **Given** a stopped database, **When** the page is refreshed, **Then** it shows a translated error message and the rest of the page keeps working.
3. **Given** a stopped API, **When** the page opens, **Then** it loads and says that the service is unavailable.

---

### User Story 3 - Check every change automatically (Priority: P1)

Every pull request is checked for formatting, code problems, types and tests before it can be merged.

**Why this priority**: The rules protect the project only if they are checked from the first feature on, especially when AI agents write code.

**Independent Test**: Open one pull request for each kind of problem and see the matching check fail.

**Acceptance Scenarios**:

1. **Given** a correct change, **When** a pull request is opened, **Then** all checks pass.
2. **Given** a formatting, code, type or test problem in the web app or API, **When** a pull request is opened, **Then** the matching check fails and shows where.
3. **Given** a local copy, **When** the developer runs the check command, **Then** it runs the same checks as the pull request.
4. **Given** a failed check, **When** someone tries to merge, **Then** merging is blocked.

---

### User Story 4 - Keep the API and web app in step (Priority: P2)

A developer changes an API model and the types, validation rules and functions used by the web app are regenerated from it.

**Why this priority**: It prevents a whole group of mistakes, but the status page can work before it is fully automatic.

**Independent Test**: Rename a field in the status response and see the web app's type check fail until it is updated.

**Acceptance Scenarios**:

1. **Given** a changed API model, **When** the generate command runs, **Then** the web app's types, validation rules and functions change with it.
2. **Given** a changed API model without regenerated code, **When** a pull request is opened, **Then** a check fails and names the command to run.
3. **Given** any API error, **When** the web app receives it, **Then** it arrives in the one shared error format with a stable code.

---

### User Story 5 - Let AI agents follow the rules (Priority: P2)

Claude Code knows the project's structure, commands and rules, and has separate agents for development, design, testing and review.

**Why this priority**: The project is a public example of this way of working, and agents need the rules before they write features.

**Independent Test**: In a new Claude Code session, ask how to run the tests and which rules apply to the API client, and get correct answers.

**Acceptance Scenarios**:

1. **Given** a new session, **When** it starts in the repository, **Then** the project instructions point to the constitution, roadmap and commands.
2. **Given** a finished change, **When** a review is requested, **Then** the code reviewer checks it against the constitution and spec, and reports findings without changing any file.
3. **Given** an agent that needs a browser, design file or GitHub, **When** it uses the matching tool, **Then** the tool is already configured, without any secret stored in the repository.
4. **Given** the tasks for a feature, **When** they are created, **Then** each task names its owner, and acceptance tests come before the code they test.
5. **Given** two tasks that can run in parallel, **When** each agent works in its own git worktree, **Then** both install, run the app and run the tests at the same time without manual steps or clashes.

---

### User Story 6 - Start from a shared look (Priority: P3)

A developer builds pages from shared components, colours, spacing and fonts.

**Why this priority**: The accounts pages need it, but the status page does not depend on it.

**Independent Test**: Change the main colour in one place and see it change in the app.

**Acceptance Scenarios**:

1. **Given** the shared design values, **When** one colour is changed, **Then** every component using it changes.
2. **Given** the base page, **When** it is opened in light or dark mode, **Then** the text and controls stay readable.

### Edge Cases

- A needed network port is already in use: the message names the port and where to change it.
- Two copies of the project run at once, for example in two git worktrees: each uses its own ports and database, and neither stops or changes the other.
- The project is used on another Linux computer: the same documented commands work.
- Two pull requests change the database structure: a check shows the conflict before merge.
- Someone tries to commit a secret: an automatic check finds it.
- An update to a dependency breaks something: exact versions are locked, so existing copies keep working.

## Structure

```mermaid
flowchart LR
  B[Browser] --> W[Web app]
  W -->|server-side calls, and the browser's /api in development| A[API]
  A --> D[(Database)]
  A -. from 002 .-> M[Test mail server]
  A -. describes itself .-> O[OpenAPI file]
  O -. generates .-> C[API client package]
  C --> W
```

## Requirements *(mandatory)*

### Functional Requirements

**Project and local use**

- **FR-001**: The repository MUST follow the structure in the constitution. This feature creates the web app, API, API client, shared components, design tokens and browser tests.
- **FR-002**: The simulation and 3D packages MUST NOT be created yet. Feature 006 adds them.
- **FR-003**: One documented command MUST install dependencies, and one MUST start the web app, API, database and test mail server.
- **FR-004**: Separate documented commands MUST exist to run all checks, run each kind of test, generate the API client, and create, apply and reset database changes.
- **FR-005**: All dependencies, container images and GitHub actions MUST have locked versions. Node, pnpm and .NET MUST have a fixed main version, which setup checks. Git, Docker and the `vp` command only need to be installed.
- **FR-006**: Settings MUST come from environment values, with a documented example file that contains no real secrets.
- **FR-007**: The product name, domain and support address MUST each be set in one place.

**Application base**

- **FR-008**: The API MUST report its own state and the state of the database, and the status page MUST show both.
- **FR-009**: The API client's types, validation rules and functions MUST be generated from the API's own description.
- **FR-010**: All API errors MUST use the shared error format with a stable code and no text meant for players.
- **FR-011**: All visible text MUST come from translation files, with English as the first language. A test language MUST show that a second one works, and it is never shown to players.
- **FR-012**: The test mail server MUST catch all emails locally, so that none reach real people.
- **FR-013**: Logs MUST let a developer follow one request from the web app through the API, and MUST NOT contain passwords, tokens or cookies.

**Quality**

- **FR-014**: Every pull request MUST be checked for formatting, code problems, types, unit tests, API tests with a real database, browser tests, outdated generated code and secrets.
- **FR-015**: The `main` (production) and `develop` (development) branches MUST accept changes only through a pull request with passing checks. Feature branches start from `develop`, and only `develop` is merged into `main`.
- **FR-016**: Each kind of test MUST have at least one working example.
- **FR-017**: Pages MUST be checked automatically for accessibility problems.

**AI tooling and documentation**

- **FR-018**: The repository MUST contain project instructions for Claude Code that link to the constitution and roadmap instead of repeating them.
- **FR-019**: The repository MUST define the four agents named in the constitution: developer, designer, QA and code reviewer. Each has a clear task, the files it may change, and only the tools it needs. The code reviewer cannot edit files.
- **FR-020**: Browser, design and GitHub tools, and the selected skills from Addy Osmani's agent-skills, MUST be configured for agents. The skills' source commit and licence MUST be recorded, and personal access MUST be kept outside the repository.
- **FR-021**: The README MUST explain the project, required tools, setup, commands and how Spec Kit and the agents are used.
- **FR-022**: The project MUST support parallel work in git worktrees. The install command MUST work in a new worktree without manual steps, the gitignored files a worktree needs MUST be listed in `.worktreeinclude`, and ports and database names MUST come from settings so that several copies can run at once.

### Key Entities

- **Status report**: the state of the API and database, the app version and the time of the check.
- **API error**: the status, a stable code, optional codes for each field, and a reference for finding it in the logs.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: A developer with the required tools goes from a fresh copy to the running app in under 15 minutes by using only the README.
- **SC-002**: After the first installation, the project starts in under 60 seconds.
- **SC-003**: All checks on a pull request finish in under 10 minutes.
- **SC-004**: A test problem of every kind listed in FR-014 is caught by its check.
- **SC-005**: A renamed API field makes the web app's type check fail every time.
- **SC-006**: The status page has no automatically detected WCAG 2.2 AA errors.
- **SC-007**: The setup works on Linux. Other systems are not tested.

## Assumptions

- Development starts in a local repository. A GitHub repository is needed before User Story 3 can be finished.
- Blocking merges may need a public repository or a paid GitHub plan. If it is not available, the rule is followed by hand until the repository is public.
- The source of truth for design values is the repository. Penpot receives a copy.

## Out of Scope

- Accounts, login and roles (002)
- Any game data, 3D scene, physics or real-time connection
- Production hosting, the domain and real emails, which come with the first deployment after 002
