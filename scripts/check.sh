#!/bin/sh
# The quick check before a push: the glossary's entries (scripts/check-glossary.sh), duplicated blocks across the
# solution (scripts/check-duplicates.sh), then whitespace and build for the projects the changes can break
# (scripts/affected-projects.sh) since the branch they are based on.
# It runs no tests: run those that cover the change with `dotnet test --filter`.
# --full adds inspectcode on the changed files (scripts/inspect.sh), unused accessors (scripts/unused-accessors.cs) and
# every affected test. It is slow: run it once for
# a batch of tickets, on the integration branch with all of them merged, and never on a single ticket.
# Run: sh scripts/check.sh [--full] [base, such as origin/development]
set -eu
full=
if [ "${1:-}" = --full ]; then full=1; shift; fi
cd "$(git rev-parse --show-toplevel)"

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

if [ -n "$(git status --porcelain)" ]; then
  echo "check: commit everything first: the checks build the working tree." >&2
  exit 1
fi
git fetch -q origin
base=${1:-$(closest_base)}
echo "check: $(git rev-parse --short HEAD) against $base"
sh scripts/check-glossary.sh
sh scripts/check-duplicates.sh
projects=$(sh scripts/affected-projects.sh "$base")
if [ -z "$projects" ]; then
  echo "check: no project affected"
  exit 0
fi
echo "$projects" | sed 's/^/  /'

started=$(date +%s)
step() {
  now=$(date +%s)
  echo "check: $1 took $((now - started)) s"
  started=$now
}
dotnet format whitespace affected.slnf --verify-no-changes --no-restore
step whitespace
dotnet build affected.slnf -warnaserror -v q -nologo
step build
if [ -z "$full" ]; then exit 0; fi
dotnet tool restore > /dev/null
sh scripts/inspect.sh affected.slnf "$base"
step inspectcode
dotnet build Hasana.slnx -v q -nologo
dotnet run scripts/unused-accessors.cs
step "unused accessors"

log=$(mktemp)
trap 'rm -f "$log"' EXIT
if ! dotnet test --solution affected.slnf --no-build > "$log" 2>&1; then
  cat "$log"
  {
    echo
    echo "check: these tests failed. One that passes on a rerun is flaky: find out why it failed and fix it."
    # Each failed test with its message and the first lines of its stack.
    awk '/^failed / { shown = 0; keep = 1; print ""; print; next }
         keep && /^  / { if (shown++ < 14) print; next }
         { keep = 0 }' "$log"
  } >&2
  exit 1
fi
grep -E '^  (total|failed|succeeded|skipped|duration):' "$log" || true
step tests
