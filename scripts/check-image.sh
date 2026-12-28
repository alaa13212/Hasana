#!/bin/sh
# Builds the Docker image, starts it with its database as compose.yaml does, and opens the main pages in it. Only the
# image holds the browser's part with methods compiled to WebAssembly, so no other test runs that code.
# Needs Docker, Node.js 22 or later, and Chrome or Edge.
# Run: sh scripts/check-image.sh <path of the browser> [image that is built already]
set -eu
cd "$(git rev-parse --show-toplevel)"
browser=${1:?the path of the browser is missing}
image=${2:-}
if [ -z "$image" ]; then
  image=hasana-check-image
  docker build -t "$image" .
fi

export HASANA_PORT="${HASANA_PORT:-18080}"
export POSTGRES_PASSWORD="${POSTGRES_PASSWORD:-hasana-check-image}"
work=$(mktemp -d)
printf 'services:\n  hasana:\n    image: %s\n    pull_policy: never\n    restart: "no"\n' "$image" > "$work/image.yaml"
compose() {
  docker compose --env-file /dev/null -p hasana-check-image -f compose.yaml -f "$work/image.yaml" "$@"
}
trap 'compose down -v >/dev/null 2>&1; rm -rf "$work"' EXIT

compose up -d
if ! curl -sS -o /dev/null --retry 60 --retry-delay 1 --retry-all-errors "http://localhost:$HASANA_PORT/" ||
  ! node scripts/check-image.mjs "http://localhost:$HASANA_PORT" "$browser"; then
  compose logs --tail 50 hasana >&2
  exit 1
fi
