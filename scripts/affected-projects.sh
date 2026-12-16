#!/bin/sh
# Writes affected.slnf, a solution filter with the projects that the changes since a commit can break: every changed
# project and every project that references one, directly or not. Their dependencies are built through references.
# Without a commit, the filter holds every project. Prints the projects, or nothing and writes no filter when none is
# affected. Run: sh scripts/affected-projects.sh [commit]
set -eu
cd "$(git rev-parse --show-toplevel)"
rm -f affected.slnf
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

git ls-files 'src/*.csproj' 'tests/*.csproj' | LC_ALL=C sort > "$work/projects"
# "dependent dependency" lines. A reference in Directory.Build.targets is one from every project.
git grep -o -E '[^\\/"]+\.csproj"' -- 'src/*.csproj' 'tests/*.csproj' Directory.Build.targets |
  sed -E 's:^([^/]*/)*([^/]+)\:(.*)\.csproj"$:\2 \3:; s:\.csproj : :; s:^Directory\.Build\.targets :* :' > "$work/references"

if [ $# -eq 0 ]; then
  echo '*' > "$work/changed"
else
  git -c core.quotePath=false diff --name-only --no-renames "$1" HEAD > "$work/files"
  while IFS= read -r file; do
    project=$(printf '%s\n' "$file" | cut -d/ -f2)
    case $file in
      src/*/* | tests/*/*)
        # A deleted or renamed project has no project file left to check.
        if grep -q "/$project\.csproj$" "$work/projects"; then echo "$project"; else echo '*'; fi ;;
      docs/* | .claude/* | .agents/*) ;;
      THIRD-PARTY-NOTICES.md | */*) echo '*' ;;
      *.md) ;;
      *) echo '*' ;;
    esac
  done < "$work/files" > "$work/changed"
fi

awk '
  FILENAME ~ /changed$/ { affected[$1] = 1; next }
  FILENAME ~ /references$/ { dependent[++count] = $1; dependency[count] = $2; next }
  { paths[++total] = $0 }
  END {
    do {
      grew = 0
      for (i = 1; i <= count; i++)
        if (dependency[i] in affected && !(dependent[i] in affected)) { affected[dependent[i]] = 1; grew = 1 }
    } while (grew)
    for (i = 1; i <= total; i++) {
      name = paths[i]; sub(/.*\//, "", name); sub(/\.csproj$/, "", name)
      if ("*" in affected || name in affected) print paths[i]
    }
  }
' "$work/changed" "$work/references" "$work/projects" > "$work/affected"

[ -s "$work/affected" ] || exit 0
{
  printf '{\n  "solution": {\n    "path": "Hasana.slnx",\n    "projects": [\n'
  sed 's:/:\\\\:g; s:.*:      "&":; $!s:$:,:' "$work/affected"
  printf '    ]\n  }\n}\n'
} > affected.slnf
cat "$work/affected"
