#!/usr/bin/env bash
# PreToolUse hook for Bash: refuses `git commit` while the current branch is main.
# The very first commit of an empty repository is allowed.
# Exit code 2 blocks the command and sends the message on stderr back to Claude.
input="$(cat)"

if ! grep -Eq '\bgit\b[^"]*\bcommit\b' <<<"$input"; then
  exit 0
fi

git rev-parse --verify --quiet HEAD >/dev/null || exit 0

if [ "$(git branch --show-current 2>/dev/null)" = "main" ]; then
  echo "Committing on main is not allowed. Switch to the feature branch first (see CLAUDE.md, Commits and branches)." >&2
  exit 2
fi
exit 0
