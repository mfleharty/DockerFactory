#!/usr/bin/env bash
# Shared helpers for the job scripts. Source it; do not run it.
#
# Every job needs these from the environment (the orchestrator passes them):
#   GH_REPO                   owner/repo the job works on
#   GH_TOKEN                  the factory PAT: push, pull requests, comments, labels
#   CLAUDE_CODE_OAUTH_TOKEN   the agent's login
#   JOB_ID                    unique per run; goes into branch names
#   LABEL_PREFIX              "docker", so labels are docker:implement and so on
#   LOG_REF                   where a human finds this run's log (text, for comments)

: "${GH_REPO:?GH_REPO is required}"
: "${GH_TOKEN:?GH_TOKEN is required}"
: "${CLAUDE_CODE_OAUTH_TOKEN:?CLAUDE_CODE_OAUTH_TOKEN is required}"
JOB_ID="${JOB_ID:-manual-$(date +%s)}"
LABEL_PREFIX="${LABEL_PREFIX:-docker}"
LOG_REF="${LOG_REF:-the output of the container}"

LABEL_IN_PROGRESS="${LABEL_PREFIX}:in-progress"
LABEL_BLOCKED="${LABEL_PREFIX}:blocked"
STATUS_MARK="<!-- factory:status -->"

log() { echo "==> $*"; }

ensure_labels() {
  gh label create "$LABEL_IN_PROGRESS" --color FBCA04 \
    --description "A Docker factory agent is working on this right now" >/dev/null 2>&1 || true
  gh label create "$LABEL_BLOCKED" --color B60205 \
    --description "A Docker factory run failed here. Its comment says how to retry" >/dev/null 2>&1 || true
}

# The token is sent as a header for this one command and never written to
# .git/config, so the agent that works in the clone cannot read it there.
git_with_token() {
  local auth
  auth="$(printf 'x-access-token:%s' "$GH_TOKEN" | base64 -w0)"
  git -c "http.https://github.com/.extraheader=AUTHORIZATION: basic $auth" "$@"
}

# Labels through the REST issues API, which treats pull requests as issues.
# (`gh pr edit` goes through GraphQL and trips over Projects classic.)
add_label() {
  gh api --method POST "repos/${GH_REPO}/issues/$1/labels" -f "labels[]=$2" --silent
}
remove_label() {
  local name
  name="$(jq -rn --arg s "$2" '$s|@uri')"
  gh api --method DELETE "repos/${GH_REPO}/issues/$1/labels/${name}" --silent >/dev/null 2>&1 || true
}

# Clones into /work/repo, on the default branch or the one given, and installs
# what the agent and the hooks need. Full history: reviews diff against base.
clone_and_prepare() {
  local branch=${1:-}
  log "Cloning $GH_REPO${branch:+ at $branch}"
  git_with_token clone --quiet ${branch:+--branch "$branch"} "https://github.com/${GH_REPO}.git" /work/repo
  cd /work/repo
  git config user.name "agent-factory[bot]"
  git config user.email "agent-factory[bot]@users.noreply.github.com"

  if [ -f package-lock.json ]; then
    log "npm ci"
    npm ci --no-audit --no-fund
  fi
  local sln
  for sln in *.sln; do
    [ -e "$sln" ] || continue
    log "dotnet restore $sln"
    dotnet restore "$sln" --nologo -v q
  done
}

require_hook() {
  if [ -d .husky ] && [ "$(git config core.hooksPath)" != ".husky/_" ]; then
    echo "The pre-commit hook is not installed (core.hooksPath is '$(git config core.hooksPath)')." >&2
    exit 1
  fi
}

# Writes /tmp/ticket.md the same way the Actions workflow did: the issue, then
# comments from people with write access, minus the factory's own status notes.
read_ticket() {
  local number=$1
  gh issue view "$number" --json number,title,body,labels,comments \
    | jq --arg mark "$STATUS_MARK" '.comments |= map(select(
        (.authorAssociation | IN("OWNER", "MEMBER", "COLLABORATOR"))
        and (.body | contains($mark) | not)))' \
    > /tmp/ticket.json
  jq -r '
    "# " + .title + "\n\n" + .body
    + (if (.comments | length) > 0
       then "\n\n## Comments\n"
         + ([.comments[] | "\n### " + .author.login + " (" + .createdAt + ")\n\n" + .body + "\n"] | join(""))
       else "" end)
  ' /tmp/ticket.json > /tmp/ticket.md
}

# Runs an agent script with no GitHub token in its environment.
run_agent() {
  env -u GH_TOKEN npx tsx "$@"
}

# Pushes HEAD to a new branch. Hooks are off: the commits already passed them.
push_branch() {
  local branch=$1
  git_with_token -c core.hooksPath=/dev/null \
    push --quiet "https://github.com/${GH_REPO}.git" "HEAD:refs/heads/${branch}"
}

default_branch() {
  gh repo view "$GH_REPO" --json defaultBranchRef --jq .defaultBranchRef.name
}

attach_args() {
  local png
  ATTACH=()
  shopt -s nullglob
  for png in /tmp/evidence/*.png; do ATTACH+=(--attach "$png"); done
  shopt -u nullglob
}
