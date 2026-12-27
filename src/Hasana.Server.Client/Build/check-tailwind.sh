#!/bin/sh
# Downloads the pinned Tailwind standalone CLI and daisyUI unless they are already there. Fails when a download does not match
# its checksum in checksums.txt.
# Usage: check-tailwind.sh <tailwind-version> <daisyui-version> <project-directory>
set -eu
tailwind_version="$1"
daisyui_version="$2"
project="$3"
tools="$project/Tools"
styles="$project/Styles"
checksums="$(dirname "$0")/checksums.txt"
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

# Prints the stored checksum of a file: checksum_of <version> <file>
checksum_of() {
  checksum="$(awk -v version="$1" -v file="$2" '$2 == version && $3 == file { print $1; exit }' "$checksums")"
  if [ -z "$checksum" ]; then
    echo "check-tailwind: no checksum for $2 $1 in $checksums" >&2
    return 1
  fi
  echo "$checksum"
}

# Downloads a file into Tools and deletes it again unless it matches: download_checked <release-url> <file> <checksum>
download_checked() {
  file="$2"
  download "$1/$file" "$tools/$file"
  actual="$(sha256sum "$tools/$file" 2>/dev/null || shasum -a 256 "$tools/$file")"
  actual="${actual%% *}"
  if [ "$3" != "$actual" ]; then
    rm -f "${tools:?}/${file:?}"
    echo "check-tailwind: checksum mismatch for $file: expected $3, got $actual" >&2
    exit 1
  fi
}

marker="$tools/tailwindcss.version"
tailwind_checksum="$(checksum_of "$tailwind_version" "$asset")"
tailwind_wanted="$tailwind_version $asset $tailwind_checksum"
if [ ! -x "$tools/tailwindcss" ] || [ "$(cat "$marker" 2>/dev/null)" != "$tailwind_wanted" ]; then
  echo "check-tailwind: downloading Tailwind CLI $tailwind_version ($asset)"
  download_checked "https://github.com/tailwindlabs/tailwindcss/releases/download/$tailwind_version" "$asset" "$tailwind_checksum"
  mv "$tools/$asset" "$tools/tailwindcss"
  chmod +x "$tools/tailwindcss"
  echo "$tailwind_wanted" > "$marker"
fi

daisyui_marker="$tools/daisyui.version"
plugin_checksum="$(checksum_of "$daisyui_version" daisyui.mjs)"
theme_checksum="$(checksum_of "$daisyui_version" daisyui-theme.mjs)"
daisyui_wanted="$daisyui_version $plugin_checksum $theme_checksum"
if [ ! -f "$styles/daisyui.mjs" ] || [ ! -f "$styles/daisyui-theme.mjs" ] || [ "$(cat "$daisyui_marker" 2>/dev/null)" != "$daisyui_wanted" ]; then
  echo "check-tailwind: downloading daisyUI $daisyui_version"
  release="https://github.com/saadeghi/daisyui/releases/download/$daisyui_version"
  download_checked "$release" daisyui.mjs "$plugin_checksum"
  download_checked "$release" daisyui-theme.mjs "$theme_checksum"
  mv "$tools/daisyui.mjs" "$tools/daisyui-theme.mjs" "$styles/"
  echo "$daisyui_wanted" > "$daisyui_marker"
fi
