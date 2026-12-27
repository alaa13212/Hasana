#!/bin/sh
# Self-check for check-tailwind.sh, check-tailwind.ps1 and their checksums.txt, with downloads replaced by local files.
# Without PowerShell it leaves out check-tailwind.ps1. Run: sh scripts/check-tailwind.test.sh
set -e
build=$(cd "$(dirname "$0")/../src/Hasana.Server.Client/Build" && pwd)
work=$(mktemp -d)
trap 'rm -rf "${work:?}"' EXIT
fail() {
  echo "FAIL: $1" >&2
  exit 1
}

version_of() { sed -n "s:.*<$1>\(.*\)</$1>.*:\1:p" "$build/tailwind.targets"; }
stored() { grep -Eq "^[0-9a-f]{64} $1 $2\$" "$build/checksums.txt" || fail "checksums.txt has no checksum for $2 $1"; }
for platform in linux-x64 linux-x64-musl linux-arm64 linux-arm64-musl macos-x64 macos-arm64 windows-x64.exe; do
  stored "$(version_of TailwindVersion)" "tailwindcss-$platform"
done
for file in daisyui.mjs daisyui-theme.mjs; do stored "$(version_of DaisyUIVersion)" "$file"; done

cd "$work"
mkdir bin
cat > bin/uname <<'STUB'
#!/bin/sh
case $1 in -s) echo Darwin ;; -m) echo arm64 ;; esac
STUB
cat > bin/curl <<'STUB'
#!/bin/sh
while [ $# -gt 1 ]; do
  [ "$1" != -o ] || out=$2
  shift
done
cp "server/${1##*/}" "$out"
STUB
cat > run.ps1 <<'STUB'
param([string] $TailwindVersion)
function Invoke-WebRequest([string] $Uri, [string] $OutFile) {
    Copy-Item "server/$(($Uri -split '/')[-1])" $OutFile -ErrorAction Stop
}
& ./build/check-tailwind.ps1 -TailwindVersion $TailwindVersion -DaisyUIVersion v2 -ProjectDirectory project
STUB
chmod +x bin/*

# Git Bash counts only a file that starts like a script as executable.
serve() {
  mkdir -p server
  for served in "$asset" daisyui.mjs daisyui-theme.mjs; do echo "#!good $served" > "server/$served"; done
}
store() {
  (cd server && sha256sum "$asset" | sed 's/ [ *]/ v1 /' && sha256sum daisyui.mjs daisyui-theme.mjs | sed 's/ [ *]/ v2 /') > build/checksums.txt
}
run() {
  case $shell in
    sh) PATH="$work/bin:$PATH" sh build/check-tailwind.sh "$1" v2 project ;;
    *) "$shell" -NoProfile -ExecutionPolicy Bypass -File run.ps1 "$1" ;;
  esac > log 2>&1
}
passes() { run v1 || { cat log >&2; fail "$shell: $1 should pass"; }; }
refuses() {
  if run "$2"; then fail "$shell: $1 should fail"; fi
  # PowerShell wraps its errors at the width of the console.
  tr -d ' \r\n' < log | grep -q "$3" || { cat log >&2; fail "$shell: $1 should fail with '$3'"; }
}

check() {
  shell=$1 asset=$2 executable=$3
  mkdir -p "$work/$executable.check/build" "$work/$executable.check/project/Styles"
  cd "$work/$executable.check"
  cp "$build"/check-tailwind.* build/
  cp ../run.ps1 .
  installed="$asset:Tools/$executable daisyui.mjs:Styles/daisyui.mjs daisyui-theme.mjs:Styles/daisyui-theme.mjs"
  serve
  store

  refuses "a version without a checksum" v9 nochecksumfor
  for file in $installed; do
    serve
    echo tampered > "server/${file%%:*}"
    refuses "a tampered ${file%%:*}" v1 "checksummismatchfor${file%%:*}"
    [ ! -e "project/${file#*:}" ] && [ ! -e "project/Tools/${file%%:*}" ] || fail "$shell: a tampered ${file%%:*} was kept"
  done

  serve
  passes "a build whose downloads match"
  for file in $installed; do
    cmp -s "server/${file%%:*}" "project/${file#*:}" || fail "$shell: ${file%%:*} was not put in place"
  done
  mv server offline
  passes "a second build, which downloads nothing"
  mv offline server

  echo "#!another" > "server/$asset"
  store
  passes "a build after a stored checksum changed"
  cmp -s "server/$asset" "project/Tools/$executable" || fail "$shell: a changed checksum should download again"
}

(check sh tailwindcss-macos-arm64 tailwindcss) &
sh_check=$!
powershell=$(command -v powershell || command -v pwsh || true)
if [ -n "$powershell" ]; then
  (check "$powershell" tailwindcss-windows-x64.exe tailwindcss.exe) &
else
  echo "check-tailwind: no PowerShell, so check-tailwind.ps1 is not checked"
  true &
fi
powershell_check=$!
failed=
wait "$sh_check" || failed=1
wait "$powershell_check" || failed=1
[ -z "$failed" ] || exit 1
echo "check-tailwind: all checks pass"
