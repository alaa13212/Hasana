#!/bin/sh
# Runs the tests of the rich text editor's script; npm installs the packages it is built from when they are not there.
set -eu
cd "$(git rev-parse --show-toplevel)/src/Hasana.Server.Client/Editor"
[ -d node_modules ] || npm ci --ignore-scripts --no-audit --no-fund --loglevel=error
node --test test/*.test.js
