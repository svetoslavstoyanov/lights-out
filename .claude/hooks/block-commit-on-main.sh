#!/usr/bin/env bash
# PreToolUse hook for Bash: refuses `git commit` while the target branch is main or develop.
# Reads the command and working folder from the hook input, and follows `git -C <dir>`.
# The very first commit of an empty repository is allowed.
# Exit code 2 blocks the command and sends the message on stderr back to Claude.
# Not covered: a command that switches branch or folder before committing,
# such as `git switch main && git commit`. GitHub's ruleset on main and develop is the backstop.
input="$(cat)"

if ! command -v jq >/dev/null 2>&1; then
  # Without jq, fall back to a rough check of the raw input in the current folder.
  grep -Eq '\bgit\b[^"]*\bcommit\b' <<<"$input" || exit 0
  git rev-parse --verify --quiet HEAD >/dev/null || exit 0
  case "$(git branch --show-current 2>/dev/null)" in
    main | develop)
      echo "Committing on main or develop is not allowed. Switch to the feature branch first (see CLAUDE.md, Commits and branches)." >&2
      exit 2
      ;;
  esac
  exit 0
fi

cmd="$(jq -r '.tool_input.command // ""' <<<"$input")"
cwd="$(jq -r '.cwd // empty' <<<"$input")"
cwd="${cwd:-$PWD}"

# Each `git [global options] commit` in the command, for example `git -C apps/api commit -m x`.
commits="$(grep -oE '(^|[^[:alnum:]_-])git([[:space:]]+(-C|-c)[[:space:]]+[^[:space:];&|]+|[[:space:]]+--[^[:space:];&|]+)*[[:space:]]+commit([[:space:]]|$)' <<<"$cmd")"
[ -n "$commits" ] || exit 0

while IFS= read -r call; do
  dir="$cwd"
  if [[ "$call" =~ -C[[:space:]]+([^[:space:];\&|]+) ]]; then
    target="${BASH_REMATCH[1]}"
    target="${target%\"}"; target="${target#\"}"; target="${target%\'}"; target="${target#\'}"
    case "$target" in
      /*) dir="$target" ;;
      *) dir="$cwd/$target" ;;
    esac
  fi
  git -C "$dir" rev-parse --verify --quiet HEAD >/dev/null 2>&1 || continue
  case "$(git -C "$dir" branch --show-current 2>/dev/null)" in
    main | develop)
      echo "Committing on main or develop is not allowed ($dir is on a protected branch). Switch to the feature branch first (see CLAUDE.md, Commits and branches)." >&2
      exit 2
      ;;
  esac
done <<<"$commits"
exit 0
