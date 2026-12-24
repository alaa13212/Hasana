#!/bin/sh
# Runs one share of a built test project, so CI can spread a long one over several machines: with 3/6, every sixth test
# starting at the third. Each share lists the tests itself in one order, so the shares together hold every test once.
# Run: sh scripts/test-shard.sh <project name> <share>/<shares>
set -eu
cd "$(git rev-parse --show-toplevel)"
runner=tests/$1/bin/Debug/net11.0/$1
share=${2%/*}
shares=${2#*/}
[ "$share" -ge 1 ] && [ "$share" -le "$shares" ]
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
"$runner" -list full/json > "$work/tests.json"
jq -r 'map(.ID) | sort | unique | .[]' "$work/tests.json" > "$work/ids"
awk -v share="$share" -v shares="$shares" 'NR % shares == share % shares { print "-id"; print }' "$work/ids" > "$work/chosen"
echo "Share $2: $(grep -vc '^-id$' "$work/chosen") of the $(wc -l < "$work/ids") test cases of $1"
[ -s "$work/chosen" ]
xargs -x -s 1000000 -n 100000 "$runner" -noColor < "$work/chosen"
