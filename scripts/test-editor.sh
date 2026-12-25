#!/bin/sh
# Runs the tests of the rich text editor's script; npm installs the packages it is built from when package-lock.json changed since the last install.
set -eu
cd "$(git rev-parse --show-toplevel)/src/Hasana.Server.Client/Editor"
if ! cmp -s package-lock.json node_modules/.installed-lock.json 2>/dev/null; then
  npm ci --ignore-scripts --no-audit --no-fund --loglevel=error
  cp package-lock.json node_modules/.installed-lock.json
fi
node --test test/*.test.js
