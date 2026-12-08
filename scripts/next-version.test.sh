#!/bin/sh
# Self-check for next-version.sh. Run: sh scripts/next-version.test.sh
set -e
dir=$(dirname "$0")
check() {
  actual=$(sh "$dir/next-version.sh" "$1" "$2")
  [ "$actual" = "$3" ] || { echo "FAIL: $1 + '$2' gave $actual, expected $3" >&2; exit 1; }
}
check v0.0.0 "" 0.0.1
check v0.3.4 "" 0.3.5
check v0.3.4 "semver:minor" 0.4.0
check v0.3.4 "semver:major" 0.4.0
check v0.9.0 "bug semver:major" 0.10.0
check v1.2.3 "semver:major" 2.0.0
check v1.2.3 "semver:minor" 1.3.0
check v1.2.3 "" 1.2.4
echo "next-version: all checks pass"
