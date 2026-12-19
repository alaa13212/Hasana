#!/bin/sh
# Checks a commit once and signs it off: builds, inspects and tests the projects its changes can break
# (scripts/affected-projects.sh), then posts a `signoff` commit status on GitHub, which the development ruleset requires.
# A tree that passed before, in any worktree of this clone, is signed off again without running anything.
#
# As the pre-push hook it reads git's "<local ref> <local sha> <remote ref> <remote sha>" lines on stdin and checks
# each pushed commit against what the remote branch held, or, for a new branch, against the remote branch it was
# made from. Run by hand, it signs off HEAD, such as an integration branch after merges on GitHub:
# sh scripts/signoff.sh --head [base commit]
set -eu
cd "$(git rev-parse --show-toplevel)"
stamps="$(git rev-parse --path-format=absolute --git-common-dir)/signoff"
mkdir -p "$stamps"
zero=0000000000000000000000000000000000000000

# The remote branch with the fewest commits between it and $1: the branch it was made from.
closest_base() {
  best=origin/development
  best_count=$(git rev-list --count "origin/development..$1")
  for ref in $(git for-each-ref --format='%(refname:short)' refs/remotes/origin); do
    [ "$ref" = "origin/HEAD" ] && continue
    [ "$ref" = "origin/$2" ] && continue
    count=$(git rev-list --count "$ref..$1")
    if [ "$count" -lt "$best_count" ]; then best=$ref; best_count=$count; fi
  done
  git rev-parse "$best"
}

# Posts the status once the commit has reached GitHub: the hook runs before the push sends it.
post_status() {
  sha=$1
  tree=$(git rev-parse "$sha^{tree}")
  nohup sh -c '
    for attempt in $(seq 1 60); do
      gh api "repos/{owner}/{repo}/statuses/$0" -f state=success -f context=signoff \
        -f description="Built, inspected and tested tree ${1%"${1#???????}"}" > /dev/null 2>&1 && exit 0
      sleep 5
    done' "$sha" "$tree" > /dev/null 2>&1 < /dev/null &
}

check() {
  sha=$1
  base=$2
  tree=$(git rev-parse "$sha^{tree}")
  if [ -f "$stamps/$tree" ]; then
    echo "signoff: tree ${tree%"${tree#???????}"} passed before"
    post_status "$sha"
    return
  fi
  if [ "$tree" != "$(git rev-parse 'HEAD^{tree}')" ] || [ -n "$(git status --porcelain)" ]; then
    echo "signoff: ${sha%"${sha#???????}"} must be the checked-out commit, with nothing uncommitted: the checks build the working tree." >&2
    exit 1
  fi
  projects=$(sh scripts/affected-projects.sh "$base")
  if [ -n "$projects" ]; then
    echo "signoff: checking"
    echo "$projects" | sed 's/^/  /'
    dotnet build affected.slnf -warnaserror -v q -nologo
    sh scripts/inspect.sh affected.slnf
    dotnet test --solution affected.slnf --no-build
  else
    echo "signoff: no project affected"
  fi
  sh scripts/next-version.test.sh > /dev/null
  touch "$stamps/$tree"
  post_status "$sha"
}

if [ "${1:-}" = "--head" ]; then
  git fetch -q origin
  sha=$(git rev-parse HEAD)
  check "$sha" "${2:-$(closest_base "$sha" "$(git branch --show-current)")}"
  exit 0
fi

while read -r local_ref local_sha remote_ref remote_sha; do
  [ "$local_sha" = "$zero" ] && continue # deleting a ref
  branch=${remote_ref#refs/heads/}
  if [ "$remote_sha" != "$zero" ] && git cat-file -e "$remote_sha" 2> /dev/null \
    && [ -f "$stamps/$(git rev-parse "$remote_sha^{tree}")" ]; then
    # What the branch held passed, so only the changes since can break anything.
    base=$remote_sha
  else
    base=$(closest_base "$local_sha" "$branch")
  fi
  check "$local_sha" "$base"
done
