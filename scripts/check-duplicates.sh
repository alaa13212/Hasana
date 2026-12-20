#!/bin/sh
# Fails when a block of 10 lines or more of C# or Razor appears twice under the given folder (default: the repository),
# in two files or twice in one: extend or extract the code that exists instead of copying it. Using directives and
# file-scoped namespaces are left out. The rules are in scripts/duplicates/.jscpd.json.
# jscpd runs on Node, which nothing else needs; npm installs it into scripts/duplicates on the first run.
# Run: sh scripts/check-duplicates.sh [folder]
set -eu
tools="$(cd "$(dirname "$0")" && pwd)/duplicates"
root="${1:-$(git -C "$tools" rev-parse --show-toplevel)}"

if ! command -v npm >/dev/null 2>&1; then
  echo "check-duplicates: install Node.js 18 or later (https://nodejs.org) to run the duplicated-block check." >&2
  exit 1
fi
# Installs again whenever package-lock.json changed since the last install.
if ! cmp -s "$tools/package-lock.json" "$tools/node_modules/.installed-lock.json" 2>/dev/null; then
  npm ci --prefix "$tools" --no-audit --no-fund --loglevel=error >&2
  cp "$tools/package-lock.json" "$tools/node_modules/.installed-lock.json"
fi

cd "$root"
if ! report=$("$tools/node_modules/.bin/jscpd" --config "$tools/.jscpd.json" --no-colors . 2>&1); then
  # The clones, without the summary table.
  printf '%s\n' "$report" | grep -v -e '^Using config' -e '^[│┌├└]' -e '^time:' >&2
  echo "check-duplicates: the blocks above are copies. Extend the code that exists, or move what both need into one place, instead of copying it." >&2
  exit 1
fi
