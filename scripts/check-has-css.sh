#!/bin/sh
# Fails when a Styles/ stylesheet under the given folder (default src) looks for something with :has() and then styles any element of a kind, such as
# "> div", or a placeholder. Browsers then restyle every such element on the page whenever one is added or removed: half a second on a long list.
# Fields are few enough on a page to be let through. It reads one line at a time, so it misses a selector nested inside the rule with the :has().
set -eu
root="${1:-src}"
element='(\*|[a-z][a-z0-9]*(\[[^]]*\])*|:(nth|first|last|only)[a-z-]*(\([^)]*\))?)'
matches=$(find "$root" \( -name bin -o -name obj -o -name node_modules \) -prune -o -type f -path '*/Styles/*.css' -print0 |
  xargs -0 grep -nHE -e ":has\(.*\)[^,{]*[[:space:]>+~]$element[[:space:]]*[,{]" -e ':has\(.*::placeholder' |
  grep -vE '[[:space:]>+~](input|textarea|select)[[:space:]]*[,{]' || true)

if [ -n "$matches" ]; then
  printf '%s\n' "$matches"
  echo "check-has-css: end the selectors above in a class of the element, or put :has() on the element itself (.row > .name:has(~ .mark), not .row:has(> .mark) > a)." >&2
  exit 1
fi
