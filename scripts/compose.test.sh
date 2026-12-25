#!/bin/sh
# Checks the addresses compose.yaml publishes Hasana's plain-HTTP port on. Run: sh scripts/compose.test.sh
set -eu
cd "$(git rev-parse --show-toplevel)"

# The host address and port the config publishes, with the variables given as the only settings.
published() {
  env -u HASANA_BIND -u HASANA_PORT "$@" docker compose --env-file /dev/null -f compose.yaml config --format json |
    node -e 'for (const port of JSON.parse(require("fs").readFileSync(0)).services.hasana.ports) console.log(`${port.host_ip ?? "every address"} ${port.published}`)'
}

check() {
  expected=$1
  shift
  actual=$(published "$@")
  if [ "$actual" != "$expected" ]; then
    echo "compose.test: with '$*' expected '$expected', got '$actual'" >&2
    exit 1
  fi
}

check "127.0.0.1 8080"
check "127.0.0.1 9000" HASANA_PORT=9000
check "0.0.0.0 8080" HASANA_BIND=0.0.0.0
echo "compose.test: ok"
