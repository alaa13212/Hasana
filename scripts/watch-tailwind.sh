#!/bin/sh
# Rebuilds wwwroot/css/app.css whenever a Razor file or Styles/ changes; run it beside `dotnet watch --project src/Hasana.Server`.
# Build once first (`dotnet build`) so the pinned Tailwind CLI and daisyUI are downloaded.
set -eu
cd "$(dirname "$0")/../src/Hasana.Server.Client"
exec ./Tools/tailwindcss -i Styles/input.css -o wwwroot/css/app.css --watch
