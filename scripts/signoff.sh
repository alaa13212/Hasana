#!/bin/sh
# Checks the checked-out commit against the branch it is based on: whitespace, build and tests for the projects its
# changes can break (scripts/affected-projects.sh). Against development it also runs inspectcode and signs the commit
# off with a `signoff` commit status; the ruleset requires only CI's `build-and-test`. A ticket branch stacked on an
# integration branch skips both: its integration pull request is inspected and signed off once its tickets are merged.
# A tree signed off before, in any worktree of this clone, is signed off again without running anything.
# Run it before pushing: sh scripts/signoff.sh [base, such as origin/development]
set -eu
cd "$(git rev-parse --show-toplevel)"
stamps="$(git rev-parse --path-format=absolute --git-common-dir)/signoff"
mkdir -p "$stamps"
short() { printf '%.7s' "$1"; }

# The remote branch with the fewest commits between it and HEAD: the branch it was made from.
closest_base() {
  best=origin/development
  best_count=$(git rev-list --count origin/development..HEAD)
  for ref in $(git for-each-ref --format='%(refname:short)' refs/remotes/origin); do
    case "$ref" in origin/HEAD | "origin/$(git branch --show-current)") continue ;; esac
    count=$(git rev-list --count "$ref..HEAD")
    if [ "$count" -lt "$best_count" ]; then best=$ref; best_count=$count; fi
  done
  echo "$best"
}

# Posts the status once the commit has reached GitHub, so it can run before the push.
post_status() {
  nohup sh -c '
    for attempt in $(seq 1 120); do
      gh api "repos/{owner}/{repo}/statuses/$0" -f state=success -f context=signoff \
        -f description="Built, inspected and tested tree $1" > /dev/null 2>&1 && exit 0
      sleep 5
    done' "$sha" "$(short "$tree")" > /dev/null 2>&1 < /dev/null &
  echo "signoff: $(short "$sha") signed off; the status reaches GitHub once the commit does"
}

# Prints each failed test with its message and the first lines of its stack.
failed_tests() {
  awk '/^failed / { shown = 0; keep = 1; print ""; print; next }
       keep && /^  / { if (shown++ < 14) print; next }
       { keep = 0 }' "$1"
}

git fetch -q origin
base=${1:-$(closest_base)}
sha=$(git rev-parse HEAD)
tree=$(git rev-parse 'HEAD^{tree}')
full=false
[ "$(git rev-parse "$base")" = "$(git rev-parse origin/development)" ] && full=true

if [ -n "$(git status --porcelain)" ]; then
  echo "signoff: commit everything first: the checks build the working tree." >&2
  exit 1
fi
if $full && [ -f "$stamps/$tree" ]; then
  echo "signoff: tree $(short "$tree") passed before"
  post_status
  exit 0
fi

echo "signoff: checking $(short "$sha") against $base"
projects=$(sh scripts/affected-projects.sh "$base")
if [ -n "$projects" ]; then
  echo "$projects" | sed 's/^/  /'
  started=$(date +%s)
  step() {
    now=$(date +%s)
    echo "signoff: $1 took $((now - started)) s"
    started=$now
  }
  dotnet format whitespace affected.slnf --verify-no-changes --no-restore
  step whitespace
  dotnet build affected.slnf -warnaserror -v q -nologo
  step build
  if $full; then
    sh scripts/inspect.sh affected.slnf
    step inspectcode
  fi
  log=$(mktemp)
  trap 'rm -f "$log"' EXIT
  if ! dotnet test --solution affected.slnf --no-build > "$log" 2>&1; then
    cat "$log"
    {
      echo
      echo "signoff: these tests failed. One that passes on a rerun is flaky: find out why it failed and fix it."
      failed_tests "$log"
    } >&2
    exit 1
  fi
  grep -E '^  (total|failed|succeeded|skipped|duration):' "$log" || true
  step tests
else
  echo "signoff: no project affected"
fi
sh scripts/next-version.test.sh > /dev/null

if $full; then
  touch "$stamps/$tree"
  post_status
else
  echo "signoff: $(short "$sha") checked against $base; its integration pull request gets inspectcode and the sign-off"
fi
