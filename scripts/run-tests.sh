#!/bin/sh
# Runs the tests of a built test project as CI does. It runs eight tests at a time, two for each processor of a runner:
# with more, it spends more time on the same tests and their database needs more connections, each of which plans every
# statement again. Methods called often are optimised at once, not after a pause in new methods, which a test run hardly
# has, and only after 200 calls, as most are never called that often. Memory is collected after each 128 MB, not each few,
# which are thousands of collections in a long run.
# Run: sh scripts/run-tests.sh <project name>
set -eu
cd "$(git rev-parse --show-toplevel)"
export DOTNET_TC_CallCountingDelayMs=0 DOTNET_TC_CallCountThreshold=200 DOTNET_GCgen0size=0x8000000
exec "tests/$1/bin/Debug/net11.0/$1" -noColor -maxThreads 8
