#!/bin/sh
# Blocks a push whose new commits mention any word in a private list.
# The list is one word or phrase per line (# comments allowed), matched case-insensitively.
# Without the list this does nothing, so it never gets in anyone else's way.
# It lives in the main checkout, which every worktree shares.
main=$(dirname "$(git rev-parse --path-format=absolute --git-common-dir)")
list="${HASANA_LEAK_WORDS:-$main/private/deployment-profile/leak-words.txt}"
[ -f "$list" ] || exit 0

words=$(mktemp)
trap 'rm -f "$words"' EXIT
sed -e 's/\r$//' -e '/^[[:space:]]*#/d' -e '/^[[:space:]]*$/d' "$list" > "$words"
[ -s "$words" ] || exit 0

zero=0000000000000000000000000000000000000000
status=0
# pre-push stdin: <local ref> <local sha> <remote ref> <remote sha>
while read -r local_ref local_sha remote_ref remote_sha; do
  [ "$local_sha" = "$zero" ] && continue # deleting a ref
  if [ "$remote_sha" = "$zero" ]; then
    range="$local_sha --not --remotes"
  else
    range="$remote_sha..$local_sha"
  fi
  # Commit messages, file paths and added lines of every new commit.
  hits=$(git log --format='commit %h%n%B' -p -U0 --no-color $range |
    grep -v '^-' | grep -i -F -f "$words")
  if [ -n "$hits" ]; then
    echo "leak-guard: $local_ref mentions words from $list:" >&2
    echo "$hits" | head -20 >&2
    status=1
  fi
done
exit $status
