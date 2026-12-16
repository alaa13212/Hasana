#!/bin/sh
# Self-check for affected-projects.sh. Run: sh scripts/affected-projects.test.sh
set -eu
script=$(cd "$(dirname "$0")" && pwd)/affected-projects.sh
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
cd "$work"
# A hook runs this with its own repository in the environment.
unset GIT_DIR GIT_INDEX_FILE GIT_WORK_TREE
git init -q
git config user.name test
git config user.email test@example.invalid
git config core.autocrlf false

project() {
  mkdir -p "$1"
  path=$1/$(basename "$1").csproj
  shift
  echo '<Project>' > "$path"
  for reference; do echo "<ProjectReference Include=\"..\\..\\src\\$reference\\$reference.csproj\" />" >> "$path"; done
  echo '</Project>' >> "$path"
}
project src/Analyzers
project src/Domain
project src/App Domain
project src/App.Server App
project src/Client App
project tests/Domain.Tests Domain
project tests/App.Server.Tests App.Server
echo '<ProjectReference Include="$(MSBuildThisFileDirectory)src/Analyzers/Analyzers.csproj" />' > Directory.Build.targets
git add -A
git commit -qm base

all="Analyzers App App.Server App.Server.Tests Client Domain Domain.Tests"
names() { sed 's:.*/::; s:\.csproj$::' | LC_ALL=C sort | tr '\n' ' ' | sed 's: $::'; }
fail() { echo "FAIL: $1" >&2; exit 1; }

# expect <projects> <file>...: the projects affected when the files change.
expect() {
  expected=$1
  shift
  for file; do mkdir -p "$(dirname "$file")"; echo change >> "$file"; done
  git add -A
  git commit -qm change
  actual=$(sh "$script" HEAD^1 | names)
  [ "$actual" = "$expected" ] || fail "$* affects '$actual', expected '$expected'"
  if [ -n "$expected" ]; then
    [ "$(grep -c '\.csproj"' affected.slnf)" -eq "$(echo "$expected" | wc -w)" ] || fail "affected.slnf does not match '$expected'"
  else
    [ ! -e affected.slnf ] || fail "affected.slnf exists although nothing is affected"
  fi
  rm -f affected.slnf
  git reset -q --hard HEAD^1
}
expect "App.Server App.Server.Tests" src/App.Server/Program.cs
expect "Client" "src/Client/صفحة.razor"
expect "App App.Server App.Server.Tests Client" src/App/Deep/File.cs
expect "App App.Server App.Server.Tests Client Domain Domain.Tests" src/Domain/Task.cs
expect "Client Domain.Tests" src/Client/a.css tests/Domain.Tests/b.cs
expect "" docs/adr/1.md README.md .claude/skills/a/SKILL.md
expect "Client" README.md src/Client/a.css
expect "$all" src/Analyzers/Rule.cs
expect "$all" Directory.Packages.props
expect "$all" tests/xunit.runner.json
expect "$all" .github/workflows/ci.yml
expect "$all" THIRD-PARTY-NOTICES.md
expect "$all" src/Removed/File.cs
[ "$(sh "$script" | names)" = "$all" ] || fail "no commit should affect every project"
echo "affected-projects: all checks pass"
