#!/usr/bin/env bash
# Checks that the tools, Spec Kit files, agents and Addy's skills are in place.
# Usage, from the repository root:  bash scripts/verify-setup.sh
set -uo pipefail

FAIL=0
ok() { printf '  \e[32mOK\e[0m    %s\n' "$1"; }
bad() {
  printf '  \e[31mFAIL\e[0m  %s\n' "$1"
  FAIL=$((FAIL + 1))
}
warn() { printf '  \e[33mWARN\e[0m  %s\n' "$1"; }
has() { command -v "$1" >/dev/null 2>&1; }
file() { if [ -f "$1" ]; then ok "$1"; else bad "$1 is missing"; fi; }

echo "Tools"
for t in git specify claude gh pnpm vp; do
  if has "$t"; then ok "$t"; else bad "$t is not installed or not on PATH"; fi
done
if has docker && docker info >/dev/null 2>&1; then
  ok "docker is running"
else bad "docker is not running, or your user is not in the docker group"; fi
if has dotnet && dotnet --list-sdks | grep -q '^10\.'; then
  ok ".NET 10 SDK"
else bad ".NET 10 SDK not found"; fi

echo "Spec Kit"
file .specify/memory/constitution.md
if grep -q '^# Lights Out Constitution' .specify/memory/constitution.md 2>/dev/null; then
  ok "constitution is the Lights Out one, not the template"
else bad "constitution is still Spec Kit's template"; fi
grep -o 'Version\*\*: [0-9.]*' .specify/memory/constitution.md 2>/dev/null | sed 's/^/        /'
file docs/roadmap.md
file specs/001-project-setup/spec.md
file specs/002-accounts/spec.md
n=$(ls -d .claude/skills/speckit-* 2>/dev/null | wc -l)
if [ "$n" -gt 0 ]; then
  ok "$n Spec Kit skills in .claude/skills"
elif ls .claude/commands/speckit* >/dev/null 2>&1; then
  ok "Spec Kit commands in .claude/commands"
else bad "no Spec Kit skills or commands found; run specify init again"; fi
for s in speckit-constitution speckit-implement; do
  if grep -q '^disable-model-invocation: true' ".claude/skills/$s/SKILL.md" 2>/dev/null; then
    ok "$s starts only when a person types it"
  else bad "$s can be started by Claude; set disable-model-invocation: true (a Spec Kit upgrade may have reset it)"; fi
done
if grep -q '^\*\*Tests\*\*: REQUIRED' .specify/templates/overrides/tasks-template.md 2>/dev/null; then
  ok "tasks template override requires tests and owners"
else bad ".specify/templates/overrides/tasks-template.md is missing or no longer requires tests"; fi
if grep -q '^\*\*Tests are REQUIRED\*\*' .claude/skills/speckit-tasks/SKILL.md 2>/dev/null &&
  grep -q '\[TaskID\] \[Owner\]' .claude/skills/speckit-tasks/SKILL.md; then
  ok "speckit-tasks requires tests and task owners"
else bad "speckit-tasks treats tests as optional or has no task owner (a Spec Kit upgrade may have reset it)"; fi

echo "Project instructions and agents"
file CLAUDE.md
file .worktreeinclude
file docs/licences.md
for a in developer designer qa code-reviewer; do file ".claude/agents/$a.md"; done
if grep -q '^tools: Read, Grep, Glob, Bash' .claude/agents/code-reviewer.md 2>/dev/null; then
  ok "code-reviewer cannot use editing tools"
else bad "code-reviewer has no tool limit"; fi

echo "Addy's skills"
SKILLS=(test-driven-development incremental-implementation source-driven-development
  frontend-ui-engineering api-and-interface-design accessibility-engineering
  browser-testing-with-devtools debugging-and-error-recovery code-review-and-quality
  security-and-hardening performance-optimization code-simplification)
for s in "${SKILLS[@]}"; do
  if [ -f ".claude/skills/$s/SKILL.md" ]; then ok "$s"; else bad "$s is missing"; fi
done
for a in .claude/agents/*.md; do
  for s in $(sed -n '/^## Skills/,/^## /p' "$a" | grep -o '^- `[a-z-]*`' | sed 's/^- `//; s/`$//'); do
    [ -f ".claude/skills/$s/SKILL.md" ] || bad "$(basename "$a") uses $s, which is not installed"
  done
  # Skills preloaded through the `skills:` list in the agent's frontmatter.
  for s in $(sed -n '/^---$/,/^---$/p' "$a" | sed -n '/^skills:/,/^[^ ]/p' | grep -o '^  - [a-z-]*' | sed 's/^  - //'); do
    if [ ! -f ".claude/skills/$s/SKILL.md" ]; then
      bad "$(basename "$a") preloads $s, which is not installed"
    elif grep -q '^disable-model-invocation: true' ".claude/skills/$s/SKILL.md"; then
      bad "$(basename "$a") preloads $s, which cannot be preloaded (disable-model-invocation: true)"
    fi
  done
done
file .claude/addy/COMMIT
file .claude/addy/LICENSE
if [ -d .claude/addy/references ]; then ok ".claude/addy/references"; else bad ".claude/addy/references is missing"; fi
for p in test-engineer code-reviewer security-auditor; do file ".claude/addy/personas/$p.md"; done

echo "Agent tools"
if has claude; then
  mcp="$(claude mcp list 2>/dev/null)"
  for m in chrome-devtools penpot; do
    if grep -q "$m" <<<"$mcp"; then ok "$m is configured"; else warn "$m is not configured"; fi
  done
fi
if has gh && gh auth status >/dev/null 2>&1; then
  ok "GitHub CLI is logged in"
else warn "GitHub CLI is not logged in (needed later, for pull requests)"; fi

echo "Git"
if git rev-parse --git-dir >/dev/null 2>&1; then
  ok "branch: $(git branch --show-current)"
  if [ -z "$(git status --porcelain)" ]; then
    ok "everything is committed"
  else warn "uncommitted changes"; fi
else bad "not a git repository"; fi

echo
if [ "$FAIL" -eq 0 ]; then echo "All required checks passed."; else echo "$FAIL check(s) failed."; fi
exit "$FAIL"
