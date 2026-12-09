#!/bin/sh
# Self-check for check-logical-css.sh. Run: sh scripts/check-logical-css.test.sh
set -e
dir=$(dirname "$0")
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
mkdir -p "$work/Styles"

expect() {
  rm -f "$work"/*.razor "$work/Styles"/*.css
  printf '%s\n' "$3" > "$work/$2"
  if sh "$dir/check-logical-css.sh" "$work" >/dev/null 2>&1; then actual=pass; else actual=fail; fi
  [ "$actual" = "$1" ] || { echo "FAIL: $2 with '$3' should $1" >&2; exit 1; }
}

for physical in ml-2 mr-4 -ml-1 pl-2 pr-0 left-0 right-3 text-left text-right rounded-l rounded-r-lg rounded-tl-md border-l border-r-2 float-left md:ml-2 'right-[3px]'; do
  expect fail Shell.razor "<div class=\"flex $physical\">x</div>"
done
for logical in ms-2 me-4 ps-2 pe-0 start-0 end-3 text-start text-end rounded-s rounded-e-lg border-s float-start dropdown-end toast-end; do
  expect pass Shell.razor "<div class=\"flex $logical\">x</div>"
done
expect pass Shell.razor '<p>Two days left until the review.</p>'
expect fail Styles/input.css '.box { margin-left: 1rem; }'
expect fail Styles/input.css '.box { left: 0; }'
expect fail Styles/input.css '.box { text-align: right; }'
expect fail Styles/input.css '.box { @apply pl-4; }'
expect pass Styles/input.css '.box { margin-inline-start: 1rem; inset-inline-start: 0; text-align: end; }'
echo "check-logical-css: all checks pass"
