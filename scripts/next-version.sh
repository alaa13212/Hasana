#!/bin/sh
# Prints the version the next release gets, from the latest vX.Y.Z tag and the merged pull request's labels:
# semver:major, semver:minor, otherwise a patch.
# Before 1.0.0 a major bump becomes a minor one, so releases stay 0.X.Y until someone tags v1.0.0 by hand.
#
# Usage: next-version.sh [last-tag] [labels]
#   Without arguments it reads the last tag from git and the labels of the pull request merged as $GITHUB_SHA.
set -e

last="${1:-$(git describe --tags --abbrev=0 --match 'v[0-9]*' 2>/dev/null || echo v0.0.0)}"
if [ $# -ge 2 ]; then
  labels="$2"
else
  labels=$(gh api "repos/$GITHUB_REPOSITORY/commits/$GITHUB_SHA/pulls" --jq '.[0].labels[].name' 2>/dev/null || true)
fi

version="${last#v}"
major="${version%%.*}"
rest="${version#*.}"
minor="${rest%%.*}"
patch="${rest#*.}"

case "$labels" in
  *semver:major*) bump=major ;;
  *semver:minor*) bump=minor ;;
  *) bump=patch ;;
esac
[ "$major" = 0 ] && [ "$bump" = major ] && bump=minor

case "$bump" in
  major) echo "$((major + 1)).0.0" ;;
  minor) echo "$major.$((minor + 1)).0" ;;
  patch) echo "$major.$minor.$((patch + 1))" ;;
esac
