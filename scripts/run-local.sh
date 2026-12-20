#!/bin/sh
# Runs this checkout's build of Hasana on its own port and throwaway PostgreSQL container, so several checkouts run side by side.
# Usage: sh scripts/run-local.sh start|seed|stop|info
#   start  starts the database and the app, and returns once the app answers; build the solution first
#   seed   sets up a fresh install with two people, a team, and a project with tasks in English and in Arabic
#   stop   stops the app and removes the database
#   info   prints this checkout's URL, ports and container name, and whether it is running; changes nothing
# The app port (7000-7999), database port (17000-17999) and container name come from a checksum of the
# checkout's path, so they stay the same across runs. When something else holds a port, start says so; set
# HASANA_RUN_SLOT (0-999) to pick another slot. The slot is remembered for this checkout (in its git directory), so
# later commands use it until HASANA_RUN_SLOT is set to something else.
# Each slot has its own host name under localhost, which browsers send to this machine, so each run keeps its own
# session cookie: browsers share a host's cookies across ports, and one run's session cookie signs another out.
# Each command that changes a running app first checks that this checkout started it, and refuses otherwise.
set -eu
cd "$(dirname "$0")/.."
# Git Bash on Windows hands Docker a rewritten path, so the checkout is recorded in its Windows form there.
here=$(pwd -W 2>/dev/null || pwd -P)
checksum=$(printf '%s' "$here" | cksum | cut -d' ' -f1)
password=a-long-local-password

fail() {
  echo "run-local: $1" >&2
  exit 1
}

# Slot: the number that picks the ports. Leading zeros are dropped, so 08 means 8 and never octal.
slot_hint="set HASANA_RUN_SLOT to another number from 0 to 999"
bad_slot() {
  fail "HASANA_RUN_SLOT must be a number from 0 to 999, not '$1'."
}
# normalise_slot <text>: prints the slot as a plain number, or stops with one message.
normalise_slot() {
  case "$1" in
    ''|*[!0-9]*) bad_slot "$1" ;;
  esac
  plain=$(printf '%s' "$1" | sed 's/^0*//')
  plain=${plain:-0}
  [ "${#plain}" -le 3 ] || bad_slot "$1"
  printf '%s' "$plain"
}
slot_file=$(git rev-parse --git-path hasana-run-slot) || fail "this script must run inside the git checkout"
if [ -n "${HASANA_RUN_SLOT:-}" ]; then
  slot=$(normalise_slot "$HASANA_RUN_SLOT")
  echo "$slot" > "$slot_file"
elif [ -f "$slot_file" ]; then
  slot=$(normalise_slot "$(cat "$slot_file")")
else
  slot=$((checksum % 1000))
fi
app_port=$((7000 + slot))
db_port=$((17000 + slot))
address=http://hasana-$slot.localhost:$app_port
container=hasana-run-pg-$checksum
state=/tmp/hasana-run-$checksum
# Before ports were per checkout, every checkout shared this container and state folder.
old_container=hasana-run-pg
old_state=/tmp/hasana-run

# owner: prints the checkout that started the running app or database, or nothing when none is recorded.
# The container's label is the record that survives a lost state folder; the state file covers a container that is gone.
owner() {
  label=$(docker inspect -f '{{index .Config.Labels "hasana.checkout"}}' "$container" 2>/dev/null || true)
  [ -n "$label" ] || label=$(cat "$state/checkout" 2>/dev/null || true)
  printf '%s' "$label"
}

# old_owner: like owner, for what the shared-port version left behind.
old_owner() {
  label=$(docker inspect -f '{{index .Config.Labels "hasana.checkout"}}' "$old_container" 2>/dev/null || true)
  [ -n "$label" ] || label=$(cat "$old_state/checkout" 2>/dev/null || true)
  printf '%s' "$label"
}

# refuse_old <command>: refuses while a run left from before belongs to another checkout.
refuse_old() {
  previous=$(old_owner)
  if [ -n "$previous" ] && [ "$previous" != "$here" ]; then
    fail "$1 refused: the old shared Hasana run (container $old_container, $old_state) was started from $previous, not from $here. Leave it alone, or run stop from $previous."
  fi
}

# listening <port>: succeeds when something accepts connections on the port.
# curl exits 7 when it cannot connect; any other exit means a connection was made, so a program holds the port.
listening() {
  code=0
  curl -s -o /dev/null -m 2 "http://127.0.0.1:$1" < /dev/null || code=$?
  [ "$code" -ne 7 ]
}

# answers: succeeds when an app answers at the address.
answers() {
  curl -s -o /dev/null -m 2 "$address"
}

# container_exists: succeeds when this checkout's database container exists.
container_exists() {
  docker inspect "$container" >/dev/null 2>&1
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

# refuse_unrecorded <command>: refuses when something is there that no checkout recorded starting.
refuse_unrecorded() {
  if container_exists; then
    fail "$1 refused: container $container exists, and no checkout recorded starting it."
  fi
  if answers; then
    fail "$1 refused: $address is answered by another program, not by a run this script started. Stop that program, or $slot_hint."
  fi
}

# require_own <command>: refuses to change a running app that another checkout started.
require_own() {
  refuse_old "$1"
  current=$(owner)
  if [ -n "$current" ] && [ "$current" != "$here" ]; then
    fail "$1 refused: the running Hasana ($address, container $container) was started from $current, not from $here. Leave it alone, or run stop from $current."
  fi
  if [ -z "$current" ]; then
    refuse_unrecorded "$1"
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
  refuse_old start
  current=$(owner)
  if [ -n "$current" ] && [ "$current" != "$here" ]; then
    fail "start refused: container $container was started from $current, not from $here. Run stop from there."
  fi
  if [ -n "$current" ] && { container_exists || answers; }; then
    fail "start refused: Hasana is already running from this checkout. Run stop first."
  fi
  if [ -z "$current" ] && container_exists; then
    fail "start refused: container $container exists, and no checkout recorded starting it."
  fi
  app="$PWD/src/Hasana.Server/bin/Debug/net11.0/Hasana.Server.dll"
  [ -f "$app" ] || fail "build the solution first: dotnet build Hasana.slnx"
  for port in "$app_port" "$db_port"; do
    if listening "$port"; then
      fail "start refused: port $port is already taken by another program. Stop that program, or $slot_hint (this checkout uses slot $slot)."
    fi
  done
  rm -rf "$state"
  mkdir -p "$state"
  echo "$here" > "$state/checkout"
  docker rm -f "$container" >/dev/null 2>&1 || true
  if ! docker run -d --name "$container" --label "hasana.checkout=$here" -e POSTGRES_DB=hasana -e POSTGRES_USER=hasana -e POSTGRES_PASSWORD=hasana \
    -p "$db_port:5432" postgres:16 >/dev/null; then
    rm -rf "$state"
    fail "docker could not start the database container"
  fi
  tries=0
  until docker exec "$container" pg_isready -q -h localhost -U hasana; do
    tries=$((tries + 1))
    [ "$tries" -lt 60 ] || fail "the database did not start"
    sleep 1
  done
  (
    cd src/Hasana.Server
    export ConnectionStrings__Hasana="Host=localhost;Port=$db_port;Database=hasana;Username=hasana;Password=hasana"
    export Hasana__SecretKey=dev-secret-key-0123456789abcdefghijklmnop ASPNETCORE_ENVIRONMENT=Development ASPNETCORE_URLS="http://localhost:$app_port"
    exec nohup dotnet "$app" > "$state/app.log" 2>&1 < /dev/null
  ) &
  echo $! > "$state/pid"
  tries=0
  until answers; do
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
  if [ "$(old_owner)" = "$here" ]; then
    docker rm -f "$old_container" >/dev/null 2>&1 || true
    if [ -f "$old_state/pid" ]; then kill "$(cat "$old_state/pid")" 2>/dev/null || true; fi
    rm -rf "$old_state"
  fi
  echo "Hasana at $address is stopped and its database removed."
}

info() {
  describe
  if answers; then echo "  status:        running"; else echo "  status:        not running"; fi
}

case "${1:-}" in
  start|seed|stop|info) "$1" ;;
  *) fail "use start, seed, stop or info" ;;
esac
