#!/bin/sh
# Runs JetBrains inspectcode on a built solution and fails on any warning or error.
# The build already ran the Roslyn analyzers, with warnings as errors, so inspectcode skips them.
# With a commit it reports only on the C# and Razor files changed since, which is quicker. It can then miss an issue the
# changes cause in another file, such as a property nothing reads any more; CI inspects every file.
# It leaves out solution-wide analysis, which takes most of its time: scripts/unused-accessors.cs finds the unused property
# accessors, and the full-inspection workflow runs everything after a merge.
# With --share 2/4 it reports on every fourth file, starting at the second, so CI can spread it over several machines. It
# then opens the whole solution, which needs a restore and the source generators but no build, and takes the files from
# the projects of the filter.
# Run: sh scripts/inspect.sh [--full | --share <share>/<shares>] [solution or solution filter] [commit]
set -e
swea=--no-swea
share=
case "${1:-}" in
  --full) swea=; shift ;;
  --share) share=$2; shift 2 ;;
esac
include=
if [ -n "$share" ]; then
  # From the largest file to the smallest, so that the shares weigh about the same.
  folders=$(grep -oE '(src|tests)[\\/]+[^\\/"]+' "${1:-Hasana.slnx}" | tr '\\' '/' | tr -s '/' | sort -u)
  include=$(git -c core.quotePath=false ls-files $folders | tr '\n' '\0' | xargs -0 wc -c | awk '$2 != "total"' |
    sort -k1,1nr -k2 | awk -v share="${share%/*}" -v shares="${share#*/}" 'NR % shares == share % shares { print $2 }')
  set -- Hasana.slnx
  [ -n "$include" ]
elif [ -n "${2:-}" ]; then
  changed=$(git -c core.quotePath=false diff --name-only --diff-filter=d "$2...HEAD" -- '*.cs' '*.razor')
  if [ -z "$changed" ]; then
    echo "inspectcode: no C# or Razor file changed"
    exit 0
  fi
  include=$changed
fi
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
# The files go in a configuration file: a command line has no room for so many.
if [ -n "$include" ]; then
  {
    echo '<InspectCodeOptions><IncludedFiles>'
    echo "$include" | sed 's|.*|<IncludedFiles>&</IncludedFiles>|'
    echo '</IncludedFiles></InspectCodeOptions>'
  } > "$work/files.xml"
fi
status=0
dotnet jb inspectcode "${1:-Hasana.slnx}" --no-build --properties:RunAnalyzers=false --jobs=0 $swea --severity=WARNING --format=Text ${include:+"--config=$work/files.xml"} --output="$work/report.txt" --verbosity=WARN > "$work/log.txt" 2>&1 || status=$?
# One such line per Razor project and pass, with nothing to act on.
grep -v "RazorSourceGenerator' generator detected" "$work/log.txt" || true
[ "$status" -eq 0 ] || exit "$status"
# Issue lines are the only ones indented under a project heading.
if grep -E '^      [^ ]' "$work/report.txt"; then
  echo "inspectcode found the issues above." >&2
  exit 1
fi
