#!/bin/sh
# Self-check for check-glossary.sh. Run: sh scripts/check-glossary.test.sh
set -e
dir=$(dirname "$0")
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

expect() {
  printf '# Hasana\n\nAn introduction.\n\n## Tasks\n\n**Intake**:\n%b\n' "$2" > "$work/GLOSSARY.md"
  if sh "$dir/check-glossary.sh" "$work/GLOSSARY.md" >/dev/null 2>&1; then actual=pass; else actual=fail; fi
  [ "$actual" = "$1" ] || { echo "FAIL: '$2' should $1" >&2; exit 1; }
}

longest=$(printf '%0400d' 0)
expect pass 'A queue of tasks.'
expect pass 'A queue of tasks.\n_Avoid_: Inbox, queue\n\n**Claim**:\nTaking one.'
expect pass "$longest"
expect fail "${longest}0"
expect pass "${longest%0000}شكر."
expect pass "$longest\n_Avoid_: ${longest}0"
expect fail 'A queue of tasks.\nIt has a second line.'
expect fail 'A queue of tasks.\n\nIt has a second paragraph.'
echo "check-glossary: all checks pass"
