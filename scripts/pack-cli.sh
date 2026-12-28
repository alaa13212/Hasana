#!/bin/sh
# Builds the CLI as one file for each system, which needs no .NET installed, and packs each with the licences:
# hasana-<system>.zip for Windows and hasana-<system>.tar.gz for the others.
# Run: sh scripts/pack-cli.sh <version> <folder for the archives> [system, such as linux-x64]...
set -eu
cd "$(git rev-parse --show-toplevel)"
version=$1
mkdir -p "$2"
archives=$(cd "$2" && pwd)
shift 2
[ $# -gt 0 ] || set -- win-x64 win-arm64 linux-x64 linux-arm64 osx-x64 osx-arm64
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
for system; do
  dotnet publish src/Hasana.Cli -c Release -r "$system" --self-contained -p:PublishSingleFile=true -p:DebugType=none \
    -p:Version="$version" -o "$work/built-$system" -v q -nologo
  folder=$work/hasana-$system
  mkdir "$folder"
  cp LICENSE THIRD-PARTY-NOTICES.md "$folder"
  case $system in
    win-*)
      cp "$work/built-$system/Hasana.Cli.exe" "$folder/hasana.exe"
      (cd "$folder" && zip -q "$archives/hasana-$system.zip" ./*) ;;
    *)
      cp "$work/built-$system/Hasana.Cli" "$folder/hasana"
      chmod +x "$folder/hasana"
      tar -czf "$archives/hasana-$system.tar.gz" -C "$folder" . ;;
  esac
done
