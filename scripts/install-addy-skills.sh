#!/usr/bin/env bash
# Copies the selected skills from Addy Osmani's agent-skills into this repository.
# Usage, from the repository root:  bash scripts/install-addy-skills.sh [commit]
# Run it again with a newer commit to update. Without a commit it uses the latest one.
set -euo pipefail

REF="${1:-}"
REPO="https://github.com/addyosmani/agent-skills.git"

SKILLS=(
  # Developer
  test-driven-development
  incremental-implementation
  source-driven-development
  frontend-ui-engineering
  api-and-interface-design
  # Designer
  accessibility-engineering
  # QA
  browser-testing-with-devtools
  debugging-and-error-recovery
  # Code reviewer
  code-review-and-quality
  security-and-hardening
  performance-optimization
  code-simplification
)
PERSONAS=(test-engineer code-reviewer security-auditor)

if [ ! -d .specify ]; then
  echo "Run this from the repository root, where the .specify folder is." >&2
  exit 1
fi

SRC="$(mktemp -d)"
trap 'rm -rf "$SRC"' EXIT

git clone --quiet "$REPO" "$SRC"
if [ -n "$REF" ]; then git -C "$SRC" checkout --quiet "$REF"; fi
COMMIT="$(git -C "$SRC" rev-parse HEAD)"

mkdir -p .claude/skills .claude/addy/personas

for s in "${SKILLS[@]}"; do
  if [ ! -d "$SRC/skills/$s" ]; then
    echo "Skill not found: $s. It may have been renamed in this commit." >&2
    exit 1
  fi
  rm -rf ".claude/skills/$s"
  cp -R "$SRC/skills/$s" .claude/skills/
done

# Shared checklists. Skills mention them as references/<file>;
# CLAUDE.md tells agents to read them from .claude/addy/references.
rm -rf .claude/addy/references
cp -R "$SRC/references" .claude/addy/references

# Personas are kept as reading material, not as separate agents.
for p in "${PERSONAS[@]}"; do
  if [ -f "$SRC/agents/$p.md" ]; then
    cp "$SRC/agents/$p.md" .claude/addy/personas/
  else
    echo "Warning: persona not found: $p" >&2
  fi
done

for f in LICENSE LICENSE.md; do
  if [ -f "$SRC/$f" ]; then cp "$SRC/$f" .claude/addy/LICENSE; fi
done
if [ ! -f .claude/addy/LICENSE ]; then
  echo "Warning: no licence file found. Check the licence before publishing." >&2
fi

echo "$COMMIT" > .claude/addy/COMMIT

echo "Copied ${#SKILLS[@]} skills from commit $COMMIT"
echo "Places where skills mention shared files:"
grep -rn "references/" .claude/skills || echo "  none"
