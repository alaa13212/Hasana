#!/bin/sh
# Rewrites every text file of the checkout that has CRLF line endings with LF. Git already stores LF, but
# dotnet format reads the files on disk and fails on the CRLF that editors and scripts on Windows write.
set -eu
tab=$(printf '\t')
git ls-files -z --eol --cached --others --exclude-standard | tr '\0' '\n' | sed -n "/ w\/\(crlf\|mixed\) /s/^[^$tab]*$tab//p" |
  while IFS= read -r file; do
    sed -i 's/\r$//' "$file"
    echo "LF line endings: $file"
  done
