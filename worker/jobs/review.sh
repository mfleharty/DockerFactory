#!/usr/bin/env bash
# Usage: review.sh <pull request number>
#
# The Docker port of .github/workflows/agent-review.yml. The agent is the
# repo's own Sandcastle script, .sandcastle/agent-workflows/review/review.ts.
#
# Memory-less on purpose: the reviewer sees the diff, CODING_STANDARDS.md and
# the ticket the PR closes, and nothing from the run that built it.
#
# It fixes what it can as commits on the PR's branch (never force-pushed),
# leaves the rest as inline comments, posts a verdict and marks the PR ready.
# If the branch moved during the run, the fixes go to a new branch and draft
# PR instead, and the original is labelled blocked so a person picks one.
set -euo pipefail
source /factory/lib.sh

PR_NUMBER="${1:?Usage: review <pull request number>}"
LABEL_TRIGGER="${LABEL_PREFIX}:review"
VERDICT=/tmp/review-verdict.md
COMMENTS=/tmp/review-comments.json # review.ts writes it to OUTPUT_DIR
export OUTPUT_DIR=/tmp
VERDICT_POSTED=""
FALLBACK_URL=""

finish() {
  local code=$?
  set +e
  local status=success retry=""
  if [ "$code" -ne 0 ] || [ -n "$FALLBACK_URL" ]; then
    add_label "$PR_NUMBER" "$LABEL_BLOCKED"
  fi
  if [ "$code" -ne 0 ]; then
    status=failure
    retry=" Re-add \`${LABEL_TRIGGER}\` to retry."
  fi
  if [ -z "$VERDICT_POSTED" ]; then
    gh pr comment "$PR_NUMBER" --body \
      "Docker review run **${status}** (job \`${JOB_ID}\`, log: ${LOG_REF}) but it posted no verdict.${retry} ${STATUS_MARK}" >/dev/null
  fi
  remove_label "$PR_NUMBER" "$LABEL_IN_PROGRESS"
  log "Review run ${status}"
  exit "$code"
}

log "Claiming pull request #${PR_NUMBER}"
ensure_labels
remove_label "$PR_NUMBER" "$LABEL_TRIGGER"
remove_label "$PR_NUMBER" "$LABEL_BLOCKED"
add_label "$PR_NUMBER" "$LABEL_IN_PROGRESS"
trap finish EXIT

gh pr view "$PR_NUMBER" --json headRefName,baseRefName,isCrossRepository,title,body > /tmp/pr.json
if [ "$(jq -r .isCrossRepository /tmp/pr.json)" = "true" ]; then
  # Same rule as the Actions factory: never run an agent with a writable
  # token on a stranger's code.
  echo "Pull request #${PR_NUMBER} comes from a fork. The factory only reviews its own repository's branches." >&2
  exit 1
fi
BRANCH="$(jq -r .headRefName /tmp/pr.json)"
BASE_REF="$(jq -r .baseRefName /tmp/pr.json)"
FALLBACK_BRANCH="${BRANCH}-${JOB_ID}"

clone_and_prepare "$BRANCH"
HEAD_SHA="$(git rev-parse HEAD)"
require_hook

log "Collecting the spec"
# The one thing read from the PR: which ticket it closes. The ticket itself
# comes from the issue, not from the PR description.
issue="$(jq -r .body /tmp/pr.json | grep -oiE '(closes|fixes|resolves) #[0-9]+' \
  | head -n1 | grep -oE '[0-9]+' || true)"
if [ -n "$issue" ]; then
  gh issue view "$issue" --json number,title,body \
    --jq '"# Ticket #" + (.number|tostring) + ": " + .title + "\n\n" + .body' > /tmp/review-spec.md
else
  echo "No spec available: this PR does not say which ticket it closes." > /tmp/review-spec.md
fi
cat /tmp/review-spec.md

log "Running the reviewer"
PR_NUMBER="$PR_NUMBER" BRANCH="$BRANCH" BASE_REF="$BASE_REF" \
  run_agent .sandcastle/agent-workflows/review/review.ts

log "Pushing the review's fixes"
if [ -n "$(git status --porcelain)" ]; then
  echo "The review left uncommitted changes. Only its commits are pushed." >&2
  git status --short
fi
TARGET="$PR_NUMBER"
if [ "$(git rev-parse HEAD)" = "$HEAD_SHA" ]; then
  log "The review made no commits. Nothing to push."
else
  git log --oneline "$HEAD_SHA..HEAD"
  # Not forced: if someone pushed to the branch during the run, it is rejected.
  if ! push_branch "$BRANCH"; then
    log "The push to $BRANCH was rejected. Pushing the fixes to $FALLBACK_BRANCH instead."
    push_branch "$FALLBACK_BRANCH"
    {
      echo "The \`${LABEL_TRIGGER}\` run on #${PR_NUMBER} committed fixes on top of \`${BRANCH}\`,"
      echo "but \`${BRANCH}\` moved during the run and the push was rejected. These are those fixes,"
      echo "so they are not lost. Keep this PR or #${PR_NUMBER}, and close the other."
      echo ""
      echo "Built unattended by Docker factory job \`${JOB_ID}\`."
    } > /tmp/review-fallback.md
    FALLBACK_URL="$(gh pr create --draft --base "$BASE_REF" --head "$FALLBACK_BRANCH" \
      --title "$(jq -r .title /tmp/pr.json) (review job ${JOB_ID})" \
      --body-file /tmp/review-fallback.md)"
    TARGET="${FALLBACK_URL##*/}"
  fi
fi

log "Posting the verdict"
[ -s "$VERDICT" ] || echo "The review run produced no verdict. Re-add \`${LABEL_TRIGGER}\` to retry." > "$VERDICT"
if [ -n "$FALLBACK_URL" ]; then
  {
    echo ""
    echo "The push of this review's fixes to \`$BRANCH\` was **rejected**: the branch moved during this run. Nothing was force-pushed."
    echo "The fixes are on \`$FALLBACK_BRANCH\`, opened as ${FALLBACK_URL}. Labelled \`${LABEL_BLOCKED}\`: keep one of the two PRs."
  } >> "$VERDICT"
fi
{
  echo ""
  echo "---"
  echo ""
  echo "Reviewed by Docker factory job \`${JOB_ID}\` (log: ${LOG_REF}). This run"
  echo "saw the diff, the standards and the ticket, and nothing else. ${STATUS_MARK}"
} >> "$VERDICT"
attach_args
gh pr comment "$PR_NUMBER" --body-file "$VERDICT" "${ATTACH[@]}" >/dev/null
VERDICT_POSTED=yes

log "Posting the inline comments"
# They go where the fixes went. review.ts already dropped every comment
# outside the diff, because GitHub rejects the whole review for one.
if [ -s "$COMMENTS" ] && [ "$(jq '.comments | length' "$COMMENTS")" -gt 0 ]; then
  gh api --method POST "repos/$GH_REPO/pulls/$TARGET/reviews" --input "$COMMENTS" --silent
else
  log "No inline comments: the review fixed or passed everything."
fi

# Ready is not approved: it means somebody has read it. Only a real verdict
# counts, pass or fail; its `## Standards:` heading is how we tell.
if grep -q '## Standards:' "$VERDICT"; then
  log "Marking #${PR_NUMBER} ready for review"
  gh pr ready "$PR_NUMBER"
else
  log "No verdict, so the PR stays a draft."
fi
