#!/bin/sh
# Downloads the pinned Tailwind standalone CLI (checksum-verified) and daisyUI unless they are already there.
# Usage: check-tailwind.sh <tailwind-version> <daisyui-version> <project-directory>
set -eu
tailwind_version="$1"
daisyui_version="$2"
project="$3"
tools="$project/Tools"
styles="$project/Styles"
mkdir -p "$tools"

case "$(uname -s)" in
  Linux) os=linux ;;
  Darwin) os=macos ;;
  *) echo "check-tailwind: unsupported OS $(uname -s)" >&2; exit 1 ;;
esac
case "$(uname -m)" in
  x86_64 | amd64) arch=x64 ;;
  aarch64 | arm64) arch=arm64 ;;
  *) echo "check-tailwind: unsupported architecture $(uname -m)" >&2; exit 1 ;;
esac
asset="tailwindcss-$os-$arch"
if [ "$os" = linux ] && { ls /lib/ld-musl-* >/dev/null 2>&1 || ldd --version 2>&1 | grep -qi musl; }; then
  asset="$asset-musl"
fi

download() {
  if command -v curl >/dev/null 2>&1; then
    curl -fsSL --retry 3 -o "$2" "$1"
  else
    wget -q -O "$2" "$1"
  fi
}

marker="$tools/tailwindcss.version"
if [ ! -x "$tools/tailwindcss" ] || [ "$(cat "$marker" 2>/dev/null)" != "$tailwind_version $asset" ]; then
  echo "check-tailwind: downloading Tailwind CLI $tailwind_version ($asset)"
  release="https://github.com/tailwindlabs/tailwindcss/releases/download/$tailwind_version"
  download "$release/$asset" "$tools/$asset"
  download "$release/sha256sums.txt" "$tools/sha256sums.txt"
  expected="$(grep " \./$asset\$" "$tools/sha256sums.txt" | cut -d ' ' -f 1)"
  actual="$(sha256sum "$tools/$asset" 2>/dev/null || shasum -a 256 "$tools/$asset")"
  actual="${actual%% *}"
  if [ -z "$expected" ] || [ "$expected" != "$actual" ]; then
    rm -f "$tools/$asset"
    echo "check-tailwind: checksum mismatch for $asset" >&2
    exit 1
  fi
  mv "$tools/$asset" "$tools/tailwindcss"
  chmod +x "$tools/tailwindcss"
  echo "$tailwind_version $asset" > "$marker"
fi

daisyui_marker="$tools/daisyui.version"
if [ ! -f "$styles/daisyui.mjs" ] || [ ! -f "$styles/daisyui-theme.mjs" ] || [ "$(cat "$daisyui_marker" 2>/dev/null)" != "$daisyui_version" ]; then
  echo "check-tailwind: downloading daisyUI $daisyui_version"
  release="https://github.com/saadeghi/daisyui/releases/download/$daisyui_version"
  download "$release/daisyui.mjs" "$styles/daisyui.mjs"
  download "$release/daisyui-theme.mjs" "$styles/daisyui-theme.mjs"
  echo "$daisyui_version" > "$daisyui_marker"
fi
