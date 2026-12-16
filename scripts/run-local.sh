#!/bin/sh
# Runs this checkout's build of Hasana at http://localhost:5218 on a throwaway PostgreSQL container.
# Usage: sh scripts/run-local.sh start|seed|stop
#   start  starts the database and the app, and returns once the app answers; build the solution first
#   seed   sets up a fresh install with two people, a team, and a project with tasks in English and in Arabic
#   stop   stops the app and removes the database
set -eu
cd "$(dirname "$0")/.."
address=http://localhost:5218
container=hasana-run-pg
state=/tmp/hasana-run
password=a-long-local-password

fail() {
  echo "run-local: $1" >&2
  exit 1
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
  if curl -s -o /dev/null "$address"; then
    fail "something already answers at $address, started from $(cat "$state/checkout" 2>/dev/null || echo 'somewhere else'). Run stop there first."
  fi
  app="$PWD/src/Hasana.Server/bin/Debug/net11.0/Hasana.Server.dll"
  [ -f "$app" ] || fail "build the solution first: dotnet build Hasana.slnx"
  rm -rf "$state"
  mkdir -p "$state"
  pwd > "$state/checkout"
  docker rm -f "$container" >/dev/null 2>&1 || true
  docker run -d --name "$container" -e POSTGRES_DB=hasana -e POSTGRES_USER=hasana -e POSTGRES_PASSWORD=hasana \
    -p 55432:5432 postgres:16 >/dev/null
  tries=0
  until docker exec "$container" pg_isready -q -h localhost -U hasana; do
    tries=$((tries + 1))
    [ "$tries" -lt 60 ] || fail "the database did not start"
    sleep 1
  done
  (
    cd src/Hasana.Server
    export ConnectionStrings__Hasana="Host=localhost;Port=55432;Database=hasana;Username=hasana;Password=hasana"
    export Hasana__SecretKey=dev-secret-key-0123456789abcdefghijklmnop ASPNETCORE_ENVIRONMENT=Development ASPNETCORE_URLS="$address"
    exec nohup dotnet "$app" > "$state/app.log" 2>&1 < /dev/null
  ) &
  echo $! > "$state/pid"
  tries=0
  until curl -s -o /dev/null "$address"; do
    tries=$((tries + 1))
    if [ "$tries" -ge 60 ] || ! kill -0 "$(cat "$state/pid")" 2>/dev/null; then
      tail -20 "$state/app.log" >&2
      fail "the app did not start"
    fi
    sleep 1
  done
  echo "Hasana answers at $address. Log: $state/app.log"
}

seed() {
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
  if [ -f "$state/pid" ]; then
    kill "$(cat "$state/pid")" 2>/dev/null || true
  fi
  docker rm -f "$container" >/dev/null 2>&1 || true
  rm -rf "$state"
  echo "Hasana is stopped and its database removed."
}

case "${1:-}" in
  start|seed|stop) "$1" ;;
  *) fail "use start, seed or stop" ;;
esac
