#!/bin/sh
# Runs the tests of a built test project as CI does. It runs eight tests at a time on a runner, two for each processor,
# and twelve on a machine of eight processors or more: with more, it spends more time on the same tests and their database
# needs more connections, each of which plans every statement again. Methods called often are optimised at once, not after
# a pause in new methods, which a test run hardly has, and only after 200 calls, as most are never called that often.
# Memory is collected after each 96 MB, not each few, which are thousands of collections in a long run. Pages of code stay
# writable, which spares mapping each of them twice. Idle threads sleep at once rather than spin, and code is not profiled
# while it runs. Tests still running long after a run should have ended are named, as one that waits for ever otherwise
# ends a run with nothing to tell which it was. Those that wait for their turn count as running, so the limit is longer
# than the whole run.
# Run: sh scripts/run-tests.sh <project name>
set -eu
cd "$(git rev-parse --show-toplevel)"
export DOTNET_TieredPGO=0 DOTNET_ThreadPool_UnfairSemaphoreSpinLimit=0
export DOTNET_TC_CallCountingDelayMs=0 DOTNET_TC_CallCountThreshold=200 DOTNET_GCgen0size=0x6000000 DOTNET_EnableWriteXorExecute=0
processors=$(getconf _NPROCESSORS_ONLN 2>/dev/null || nproc)
threads=8
[ "$processors" -lt 8 ] || threads=12
overdue=120
[ "$1" != Hasana.Server.Apis.Tests ] || overdue=600
exec "tests/$1/bin/Debug/net11.0/$1" -noColor -maxThreads "$threads" -longRunning "$overdue"
