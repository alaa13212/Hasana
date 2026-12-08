#!/bin/sh
# Runs JetBrains inspectcode on a built solution and fails on any warning or error.
set -e
report="${TMPDIR:-/tmp}/hasana-inspectcode.txt"
dotnet jb inspectcode Hasana.slnx --no-build --severity=WARNING --format=Text --output="$report" --verbosity=WARN
# Issue lines are the only ones indented under a project heading.
if grep -E '^      [^ ]' "$report"; then
  echo "inspectcode found the issues above." >&2
  exit 1
fi
