#!/bin/sh
# Fails when a tracked file holds a ponytail comment.
if git grep -n -I -i "ponytail:" -- . ':!CODE_STANDARDS.md' ':!scripts/no-ponytail.sh' ':!src/Hasana.Analyzers' ':!tests/Hasana.Analyzers.Tests'; then
  echo "Remove the ponytail comments above (CODE_STANDARDS.md, Comments)." >&2
  exit 1
fi
