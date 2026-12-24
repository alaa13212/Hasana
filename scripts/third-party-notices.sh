#!/bin/sh
# Writes THIRD-PARTY-NOTICES.md from the packages Hasana.Server ships with, those joined into the rich text editor's script and
# the Tailwind and daisyUI versions in use.
# With --check, writes nothing and fails when the committed file is out of date.
set -eu
cd "$(dirname "$0")/.."
targets=src/Hasana.Server.Client/Build/tailwind.targets
tailwind=$(sed -n 's:.*<TailwindVersion>\(.*\)</TailwindVersion>.*:\1:p' "$targets")
daisyui=$(sed -n 's:.*<DaisyUIVersion>\(.*\)</DaisyUIVersion>.*:\1:p' "$targets")
work="${TMPDIR:-/tmp}/hasana-notices.$$"
mkdir -p "$work"
trap 'rm -rf "$work"' EXIT
dotnet nuget-license -i src/Hasana.Server/Hasana.Server.csproj -t -ignore "Microsoft.CodeAnalysis.*;Microsoft.EntityFrameworkCore.Analyzers" -o Markdown -fo "$work/packages.md"
sed 's/ *|$/ |/' "$work/packages.md" | tr -d '\r' > "$work/table.md"
editor=src/Hasana.Server.Client/Editor
[ "$editor/node_modules/.package-lock.json" -nt "$editor/package-lock.json" ] || (cd "$editor" && npm ci --ignore-scripts --no-audit --no-fund --silent)
node "$editor/build.mjs" --notices > "$work/editor.md"
awk -v tailwind="$tailwind" -v daisyui="$daisyui" -v table="$work/table.md" -v editor="$work/editor.md" '
  /^@NUGET_TABLE@$/ { while ((getline line < table) > 0) print line; next }
  /^@EDITOR_TABLE@$/ { while ((getline line < editor) > 0) print line; next }
  { gsub(/@TAILWIND_VERSION@/, tailwind); gsub(/@DAISYUI_VERSION@/, daisyui); print }
' scripts/third-party-notices.template.md > "$work/THIRD-PARTY-NOTICES.md"
if [ "${1:-}" = "--check" ]; then
  if ! diff -u THIRD-PARTY-NOTICES.md "$work/THIRD-PARTY-NOTICES.md"; then
    echo "THIRD-PARTY-NOTICES.md is out of date. Run: sh scripts/third-party-notices.sh" >&2
    exit 1
  fi
else
  cp "$work/THIRD-PARTY-NOTICES.md" THIRD-PARTY-NOTICES.md
fi
