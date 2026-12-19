#!/bin/sh
# Runs JetBrains inspectcode on a built solution and fails on any warning or error.
# The build already ran the Roslyn analyzers, with warnings as errors, so inspectcode skips them.
# Run: sh scripts/inspect.sh [solution or solution filter]
set -e
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
status=0
dotnet jb inspectcode "${1:-Hasana.slnx}" --no-build --properties:RunAnalyzers=false --jobs=0 --severity=WARNING --format=Text --output="$work/report.txt" --verbosity=WARN > "$work/log.txt" 2>&1 || status=$?
# One such line per Razor project and pass, with nothing to act on.
grep -v "RazorSourceGenerator' generator detected" "$work/log.txt" || true
[ "$status" -eq 0 ] || exit "$status"
# Issue lines are the only ones indented under a project heading.
if grep -E '^      [^ ]' "$work/report.txt"; then
  echo "inspectcode found the issues above." >&2
  exit 1
fi
