#!/bin/sh
# Fails when an entry of the glossary (default GLOSSARY.md) has a definition over 400 characters, or more than one
# line of definition and one _Avoid_ line. What belongs in an entry: docs/agents/domain.md, "Write an entry".
set -eu
# In the C locale every awk counts bytes, so the continuation bytes of UTF-8 are taken out to count characters.
LC_ALL=C awk '
  function report(message) { print FILENAME ":" FNR ": " term " " message; failed = 1 }
  { sub(/\r$/, ""); gsub(/[\200-\277]/, "") }
  /^\*\*.*:$/ { term = $0; lines = 0; next }
  /^#/ { term = ""; next }
  term == "" || $0 == "" || /^_Avoid_: / { next }
  {
    if (++lines > 1) report("has more than one line of definition")
    if (length($0) > 400) report("has a definition of " length($0) " characters; the most is 400")
  }
  END { exit failed }
' "${1:-GLOSSARY.md}" || {
  echo "check-glossary: say in one or two sentences what the term is, not how the feature behaves (docs/agents/domain.md)." >&2
  exit 1
}
