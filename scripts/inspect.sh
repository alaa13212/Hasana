#!/bin/sh
# Runs JetBrains inspectcode on a built solution and fails on any warning or error.
# The build already ran the Roslyn analyzers, with warnings as errors, so inspectcode skips them.
# With a commit it reports only on the C# and Razor files changed since, which is quicker. It can then miss an issue the
# changes cause in another file, such as a property nothing reads any more; CI inspects every file.
# Run: sh scripts/inspect.sh [solution or solution filter] [commit]
set -e
include=
if [ -n "${2:-}" ]; then
  changed=$(git -c core.quotePath=false diff --name-only --diff-filter=d "$2...HEAD" -- '*.cs' '*.razor')
  if [ -z "$changed" ]; then
    echo "inspectcode: no C# or Razor file changed"
    exit 0
  fi
  include=$(echo "$changed" | paste -sd ';' -)
  # Windows takes 32,767 characters on a command line. A longer list inspects every file.
  if [ "${#include}" -gt 30000 ]; then include=; fi
fi
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
status=0
dotnet jb inspectcode "${1:-Hasana.slnx}" --no-build --properties:RunAnalyzers=false --jobs=0 --severity=WARNING --format=Text ${include:+"--include=$include"} --output="$work/report.txt" --verbosity=WARN > "$work/log.txt" 2>&1 || status=$?
# One such line per Razor project and pass, with nothing to act on.
grep -v "RazorSourceGenerator' generator detected" "$work/log.txt" || true
[ "$status" -eq 0 ] || exit "$status"
# Issue lines are the only ones indented under a project heading.
if grep -E '^      [^ ]' "$work/report.txt"; then
  echo "inspectcode found the issues above." >&2
  exit 1
fi
