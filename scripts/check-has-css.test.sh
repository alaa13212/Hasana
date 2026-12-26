#!/bin/sh
# Self-check for check-has-css.sh. Run: sh scripts/check-has-css.test.sh
set -e
dir=$(dirname "$0")
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
mkdir -p "$work/Styles"

expect() {
  printf '%s\n' "$2" > "$work/Styles/input.css"
  if sh "$dir/check-has-css.sh" "$work" >/dev/null 2>&1; then actual=pass; else actual=fail; fi
  [ "$actual" = "$1" ] || { echo "FAIL: '$2' should $1" >&2; exit 1; }
}

for costly in '.row:has(.menu) > div' '.box:has(#files) .form > button[type=submit]' '.grid :is(.name:has(> .project), .project) > bdi' '.toggle:has(:checked) > :nth-child(2)' '.row:has(.menu) *' \
  '.field:has(> input[disabled]) ::placeholder' '.field:has(> input[disabled])::placeholder'; do
  expect fail "$costly {"
  expect fail "$costly,"
done
for cheap in '.row > div:has(.menu)' '.row:has(> .menu)' '.row:not(:has(*))' '.row:has(> .menu, > .bar) > .name' '.row:has(.menu)::after' '.bar:has(> .chip) > input' 'body:has(.bar) #message' '.row > div'; do
  expect pass "$cheap {"
done
echo "check-has-css: all checks pass"
