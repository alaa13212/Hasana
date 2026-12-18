#!/bin/sh
# Runs this checkout's build of Hasana on its own port and throwaway PostgreSQL container, so several checkouts run side by side.
# Usage: sh scripts/run-local.sh start|seed|stop|info
#   start  starts the database and the app, and returns once the app answers; build the solution first
#   seed   sets up a fresh install with two people, a team, and a project with tasks in English and in Arabic
#   stop   stops the app and removes the database
#   info   prints this checkout's URL, ports and container name, and whether it is running; changes nothing
# The app port (7000-7999), database port (17000-17999) and container name come from a hash of the checkout's
# path, so they stay the same across runs. When two checkouts hash to the same slot, or something else holds a
# port, start says so; set HASANA_RUN_SLOT (0-999) to pick another slot.
# Each command that changes a running app first checks that this checkout started it, and refuses otherwise.
set -eu
cd "$(dirname "$0")/.."
# Git Bash on Windows hands Docker a rewritten path, so the checkout is recorded in its Windows form there.
here=$(pwd -W 2>/dev/null || pwd -P)
id=$(printf '%s' "$here" | cksum | cut -d' ' -f1)
slot=${HASANA_RUN_SLOT:-$((id % 1000))}
case "$slot" in
  ''|*[!0-9]*) echo "run-local: HASANA_RUN_SLOT must be a number from 0 to 999" >&2; exit 1 ;;
esac
[ "$slot" -lt 1000 ] || { echo "run-local: HASANA_RUN_SLOT must be a number from 0 to 999" >&2; exit 1; }
app_port=$((7000 + slot))
db_port=$((17000 + slot))
address=http://localhost:$app_port
container=hasana-run-pg-$id
state=/tmp/hasana-run-$id
# Before ports were per checkout, every checkout shared this container and state folder.
old_container=hasana-run-pg
old_state=/tmp/hasana-run
password=a-long-local-password

fail() {
  echo "run-local: $1" >&2
  exit 1
}

# owner: prints the checkout that started the running app or database, or nothing when none is recorded.
# The container's label is the record that survives a lost state folder; the state file covers a container that is gone.
owner() {
  label=$(docker inspect -f '{{index .Config.Labels "hasana.checkout"}}' "$container" 2>/dev/null || true)
  [ -n "$label" ] || label=$(cat "$state/checkout" 2>/dev/null || true)
  printf '%s' "$label"
}

# listening <port>: succeeds when something accepts connections on the port (curl exits 7 when it cannot connect).
listening() {
  code=0
  curl -s -o /dev/null -m 2 "telnet://127.0.0.1:$1" < /dev/null || code=$?
  [ "$code" -ne 7 ]
}

# running: succeeds when an app answers at the address or the database container exists.
running() {
  curl -s -o /dev/null -m 2 "$address" || docker inspect "$container" >/dev/null 2>&1
}

# describe: prints this checkout's URL, ports and container.
describe() {
  echo "Hasana for $here"
  echo "  URL:           $address"
  echo "  app port:      $app_port"
  echo "  database port: $db_port"
  echo "  container:     $container"
  echo "  log:           $state/app.log"
}

# require_own <command>: refuses to change a running app that another checkout started.
require_own() {
  current=$(owner)
  if [ -n "$current" ] && [ "$current" != "$here" ]; then
    fail "$1 refused: the running Hasana ($address, container $container) was started from $current, not from $here. Leave it alone, or run stop from $current."
  fi
  if [ -z "$current" ] && running; then
    fail "$1 refused: something is running at $address or as container $container, and no checkout recorded starting it."
  fi
}

# call <person> <route> <json arguments>: prints the result of a service call made as that person.
call() {
  # The JSON goes through standard input: Windows garbles Arabic in command-line arguments.
  answer=$(printf '%s' "$3" | curl -sS -b "$state/$1.cookies" -c "$state/$1.cookies" -H "Origin: $address" \
    -H 'Content-Type: application/json' --data-binary @- "$address/api/v1/$2")
  case "$answer" in
    *'"status":"Error"'*|'') fail "$2 answered: $answer" ;;
  esac
  printf '%s' "$answer" | sed 's/.*"result"://; s/}$//'
}

# field <name>: prints the first value of a JSON field read from standard input.
field() {
  grep -o "\"$1\":[^,}]*" | head -1 | sed "s/^[^:]*://; s/\"//g"
}

start() {
  current=$(owner)
  if [ -n "$current" ] && [ "$current" != "$here" ]; then
    fail "start refused: container $container is already running from $current (HASANA_RUN_SLOT=$slot collides with that checkout). Run stop from there, or set HASANA_RUN_SLOT to another number from 0 to 999."
  fi
  if [ -z "$current" ] && running; then
    fail "start refused: something already holds $address or container $container, and no checkout recorded starting it. Stop it, or set HASANA_RUN_SLOT to another number from 0 to 999."
  fi
  if [ -n "$current" ] && running; then
    fail "start refused: Hasana is already running from this checkout. Run stop first."
  fi
  app="$PWD/src/Hasana.Server/bin/Debug/net11.0/Hasana.Server.dll"
  [ -f "$app" ] || fail "build the solution first: dotnet build Hasana.slnx"
  for port in "$app_port" "$db_port"; do
    if listening "$port"; then
      fail "start refused: port $port is already taken by another program. Stop that program, or set HASANA_RUN_SLOT to another number from 0 to 999 (this checkout uses slot $slot)."
    fi
  done
  rm -rf "$state"
  mkdir -p "$state"
  echo "$here" > "$state/checkout"
  docker rm -f "$container" >/dev/null 2>&1 || true
  docker run -d --name "$container" --label "hasana.checkout=$here" -e POSTGRES_DB=hasana -e POSTGRES_USER=hasana -e POSTGRES_PASSWORD=hasana \
    -p "$db_port:5432" postgres:16 >/dev/null
  tries=0
  until docker exec "$container" pg_isready -q -h localhost -U hasana; do
    tries=$((tries + 1))
    [ "$tries" -lt 60 ] || fail "the database did not start"
    sleep 1
  done
  (
    cd src/Hasana.Server
    export ConnectionStrings__Hasana="Host=localhost;Port=$db_port;Database=hasana;Username=hasana;Password=hasana"
    export Hasana__SecretKey=dev-secret-key-0123456789abcdefghijklmnop ASPNETCORE_ENVIRONMENT=Development ASPNETCORE_URLS="$address"
    exec nohup dotnet "$app" > "$state/app.log" 2>&1 < /dev/null
  ) &
  echo $! > "$state/pid"
  tries=0
  until curl -s -o /dev/null -m 2 "$address"; do
    tries=$((tries + 1))
    if [ "$tries" -ge 60 ] || ! kill -0 "$(cat "$state/pid")" 2>/dev/null; then
      tail -20 "$state/app.log" >&2
      fail "the app did not start"
    fi
    sleep 1
  done
  echo "Hasana answers at $address"
  describe
}

seed() {
  require_own seed
  [ -d "$state" ] || fail "run start first"
  call sara SetupService/SetUp "[{\"organisationName\":\"Al Noor\",\"timeZone\":\"Asia/Riyadh\",\"adminName\":\"Sara Nasser\",\"adminEmail\":\"sara@example.com\",\"password\":\"$password\"}]" >/dev/null
  token=$(call sara InviteService/Invite '[{"name":"Omar Haddad","email":"omar@example.com"}]' | field token)
  call omar InviteService/Accept "[{\"token\":\"$token\",\"password\":\"$password\"}]" >/dev/null
  sara=$(call sara SignInService/GetState '[]' | sed 's/.*"person"://' | field id)
  omar=$(call omar SignInService/GetState '[]' | sed 's/.*"person"://' | field id)
  team=$(call sara TeamService/CreateTeam '[{"name":"Marketing"}]')
  call sara TeamService/SetMember "[{\"teamId\":$team,\"personId\":$sara,\"role\":\"Lead\"}]" >/dev/null
  call sara TeamService/SetMember "[{\"teamId\":$team,\"personId\":$omar,\"role\":\"Member\"}]" >/dev/null
  project=$(call sara ProjectService/CreateProject "[{\"name\":\"Spring campaign\",\"teamId\":$team}]")
  for name in 'Write the launch announcement' 'Sketch the hero banner' 'Book the photo studio'; do
    call sara TaskService/QuickAdd "[{\"projectId\":$project,\"name\":\"$name\"}]" >/dev/null
  done
  arabic=$(call sara ProjectService/CreateProject "[{\"name\":\"حملة الربيع\",\"teamId\":$team}]")
  for name in 'كتابة إعلان الإطلاق' 'رسم اللافتة الرئيسية' 'حجز استوديو التصوير'; do
    call sara TaskService/QuickAdd "[{\"projectId\":$arabic,\"name\":\"$name\"}]" >/dev/null
  done
  echo "Sign in as sara@example.com (workspace admin, lead of Marketing) or omar@example.com (member), password $password."
  echo "Projects with three tasks each: $address/projects/$project (English), $address/projects/$arabic (Arabic)."
}

stop() {
  require_own stop
  if [ -f "$state/pid" ]; then
    kill "$(cat "$state/pid")" 2>/dev/null || true
  fi
  docker rm -f "$container" >/dev/null 2>&1 || true
  rm -rf "$state"
  # Leftovers of the shared-port version: remove them only when this checkout started them.
  if [ "$(docker inspect -f '{{index .Config.Labels "hasana.checkout"}}' "$old_container" 2>/dev/null || true)" = "$here" ]; then
    docker rm -f "$old_container" >/dev/null 2>&1 || true
    if [ -f "$old_state/pid" ]; then kill "$(cat "$old_state/pid")" 2>/dev/null || true; fi
    rm -rf "$old_state"
  fi
  echo "Hasana at $address is stopped and its database removed."
}

case "${1:-}" in
  start|seed|stop) "$1" ;;
  info)
    describe
    if curl -s -o /dev/null -m 2 "$address"; then echo "  status:        running"; else echo "  status:        not running"; fi
    ;;
  *) fail "use start, seed, stop or info" ;;
esac
