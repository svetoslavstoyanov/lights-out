# 0003: What must be true before a merge

**Date**: 2026-12-25 | **Status**: Accepted

## Context

The GitHub ruleset for `develop` and `main` required a pull request, but not that its checks pass. A pull request with failed checks could be merged.

## Decision

Two rulesets are active. Nobody can bypass them, not even the owner of the repository.

**"protect main and develop"**, for both branches:

- Changes arrive through a pull request. No approval is required.
- The branches cannot be deleted or force-pushed.
- These nine checks from GitHub Actions must pass: `web`, `api`, `browser`, `tooling (1)`, `tooling (2)`, `tooling (3)`, `generated`, `secrets` and `release-source`.

**"keep branches up to date with develop"**, for `develop` only:

- A branch must contain the newest `develop` before it is merged. GitHub only offers this together with a required check, so the ruleset names `web`.

## Reasons

- Two features can each pass alone and fail together, for example with two conflicting database changes. An up-to-date branch runs the checks on the combined code.
- `main` does not have the second rule. Each release leaves a merge commit on `main` that `develop` does not have, so `develop` would count as outdated at every release.
- Only results from GitHub Actions count, so another app cannot report a check with the same name.

## Consequences

- When `develop` changes, open feature branches must take in the change and run the checks again.
- A job in `.github/workflows/checks.yml` that is renamed, added, removed or split differently needs the same change in the rulesets. Otherwise a pull request waits for a check that never reports, or a new job does not block a merge.
- A person agrees to every change of the rulesets first.
