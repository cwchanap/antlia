#!/bin/sh
set -eu
cd "$(dirname "$0")"
GODOT_BIN="${GODOT_BIN:-/Applications/Godot_mono.app/Contents/MacOS/Godot}"
revision=$(git rev-parse --short HEAD 2>/dev/null || printf 'unversioned')
printf 'Rebuilding Antila in %s (HEAD %s)\n' "$PWD" "$revision"
dotnet build Antila.csproj --no-incremental --nologo -p:UseSharedCompilation=false
"$GODOT_BIN" --headless --editor --path "$PWD" --import --quit >/dev/null
exec "$GODOT_BIN" --path "$PWD" "$@"
