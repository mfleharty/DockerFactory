#!/usr/bin/env bash
# Usage: implement.sh <issue number>
#
# The Docker port of .github/workflows/agent-implement.yml: build one ticket
# and open a draft pull request. The agent itself is the repo's own Sandcastle
# script, .sandcastle/agent-workflows/implement/implement.ts.
set -euo pipefail
source /factory/lib.sh

ISSUE_NUMBER="${1:?Usage: implement <issue number>}"
LABEL_TRIGGER="${LABEL_PREFIX}:implement"
BRANCH="${LABEL_PREFIX}/issue-${ISSUE_NUMBER}-${JOB_ID}"
PR_URL=""

finish() {
  local code=$?
  set +e
  local status=success where="" retry=""
  if [ "$code" -ne 0 ]; then
    status=failure
    gh issue edit "$ISSUE_NUMBER" --add-label "$LABEL_BLOCKED" >/dev/null
    retry=" Re-add \`${LABEL_TRIGGER}\` to retry."
  fi
  [ -n "$PR_URL" ] && where=" Pull request: ${PR_URL}, from \`${BRANCH}\`."
  gh issue comment "$ISSUE_NUMBER" --body \
    "Docker implementer run **${status}** (job \`${JOB_ID}\`, log: ${LOG_REF}).${where}${retry} ${STATUS_MARK}" >/dev/null
  gh issue edit "$ISSUE_NUMBER" --remove-label "$LABEL_IN_PROGRESS" >/dev/null
  log "Implementer run ${status}"
  exit "$code"
}

log "Claiming #${ISSUE_NUMBER}"
ensure_labels
gh issue edit "$ISSUE_NUMBER" --remove-label "$LABEL_TRIGGER" >/dev/null 2>&1 || true
gh issue edit "$ISSUE_NUMBER" --remove-label "$LABEL_BLOCKED" >/dev/null 2>&1 || true
gh issue edit "$ISSUE_NUMBER" --add-label "$LABEL_IN_PROGRESS" >/dev/null
trap finish EXIT

clone_and_prepare
git checkout --quiet -b "$BRANCH"
BASE="$(git rev-parse HEAD)"
require_hook

log "Reading the ticket"
read_ticket "$ISSUE_NUMBER"
cat /tmp/ticket.md

log "Running the agent"
run_agent .sandcastle/agent-workflows/implement/implement.ts

log "Checking the agent committed"
if [ "$(git rev-list --count "$BASE..HEAD")" -eq 0 ]; then
  echo "The agent finished without committing anything. Nothing to open a PR for." >&2
  git status --short
  exit 1
fi
if [ -n "$(git status --porcelain)" ]; then
  echo "The agent left uncommitted changes. The PR would not contain them." >&2
  git status --short
  exit 1
fi
git log --oneline "$BASE..HEAD"

log "Pushing $BRANCH"
push_branch "$BRANCH"

log "Opening the draft pull request"
title="$(gh issue view "$ISSUE_NUMBER" --json title --jq .title)"
body_file=/tmp/pr-body.md
[ -s "$body_file" ] || echo "Built by the Docker implementer." > "$body_file"
{
  echo ""
  echo "---"
  echo ""
  echo "Closes #${ISSUE_NUMBER}. Built unattended by Docker factory job \`${JOB_ID}\`."
  echo "Nobody has read this yet. That is what the draft state is for."
} >> "$body_file"
attach_args
PR_URL="$(gh pr create --draft \
  --base "$(default_branch)" --head "$BRANCH" \
  --title "$title" --body-file "$body_file" "${ATTACH[@]}")"
log "Opened $PR_URL"
