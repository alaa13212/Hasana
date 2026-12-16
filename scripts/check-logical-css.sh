#!/bin/sh
# Fails when a .razor file or a Styles/ stylesheet under the given folder (default src) uses a physical
# left/right Tailwind class or CSS property instead of its logical form (ms-, pe-, start-, text-end...).
set -eu
root="${1:-src}"
q="[:space:]\"'\`"
classes="(^|[$q:!])-?(m[lr]|p[lr]|left|right|scroll-[mp][lr])-[^$q]+|(^|[$q:!])-?(border|rounded)-([lr]|[tb][lr])(-[^$q]+)?(\$|[$q])|(^|[$q:!])(text|float|clear)-(left|right)(\$|[$q])"
properties="(^|[^-[:alnum:]])((margin|padding|border|scroll-margin|scroll-padding)-(left|right)|(left|right)[[:space:]]*:|(text-align|float|clear)[[:space:]]*:[[:space:]]*(left|right))"

# One grep over all the files: starting a process for each file takes seconds on Windows.
matches=$(find "$root" \( -name bin -o -name obj -o -name Tools -o -name node_modules \) -prune -o -type f \( -name '*.razor' -o -path '*/Styles/*.css' \) -print0 |
  xargs -0 grep -nHE -e "$classes" -e "$properties" || true)

if [ -n "$matches" ]; then
  printf '%s\n' "$matches"
  echo "check-logical-css: use logical classes (ms-, me-, ps-, pe-, start-, end-, text-start, text-end, rounded-s-...) instead of the physical ones above." >&2
  exit 1
fi
