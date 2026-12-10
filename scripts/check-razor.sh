#!/bin/sh
# Fails when a page under the given folder (default src) writes raw controls, lists or tables instead of
# composing components, or when two components repeat one shape for different types instead of one generic component.
set -eu
root="${1:-src}"
raw='<(button|input|select|textarea|label|form|table|ul|ol)([[:space:]>/]|$)'
min_shape_length=200

found=0
for file in $(find "$root" \( -name bin -o -name obj -o -name node_modules \) -prune -o -type f -path '*/Pages/*.razor' -print); do
  if matches=$(grep -nE "$raw" "$file"); then
    printf '%s\n' "$matches" | sed "s|^|$file:|"
    echo "check-razor: build this page from components in Components/ and Forms/ instead of the raw markup above." >&2
    found=1
  fi
done

shapes=$(mktemp)
trap 'rm -f "$shapes"' EXIT
for file in $(find "$root" \( -name bin -o -name obj -o -name node_modules \) -prune -o -type f -name '*.razor' -print); do
  shape=$(grep -vE '^[[:space:]]*///' "$file" | sed -E 's/"[^"]*"/""/g; s/[A-Z][A-Za-z0-9_]*/X/g' | tr -d '[:space:]')
  if [ "${#shape}" -ge "$min_shape_length" ]; then
    printf '%s %s\n' "$(printf '%s' "$shape" | cksum | cut -d' ' -f1)" "$file" >> "$shapes"
  fi
done
repeated=$(cut -d' ' -f1 "$shapes" | sort | uniq -d)
for sum in $repeated; do
  grep "^$sum " "$shapes" | cut -d' ' -f2- | sed 's|$|: same shape as another component|'
  echo "check-razor: make the components above one generic component (@typeparam) and pass the type." >&2
  found=1
done

exit "$found"
