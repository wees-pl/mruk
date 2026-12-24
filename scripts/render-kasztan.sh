#!/bin/bash
# Renders Kasztan's pictures again with Blender (4.2 or newer), using the graphics card.
# Usage: scripts/render-kasztan.sh [samples]   More samples are cleaner and slower. Default: 192.
# You can stop it with Ctrl+C and run it again: finished pictures are kept.
set -euo pipefail
cd "$(dirname "$0")/.."
samples="${1:-192}"
blender="$(command -v blender || true)"
[ -n "$blender" ] || blender="/Applications/Blender.app/Contents/MacOS/Blender"
[ -x "$blender" ] || { echo "Blender was not found."; exit 1; }

new="art/kasztan/new-frames"
mkdir -p "$new"
"$blender" -b --factory-startup -P art/kasztan/rig.py -- "$PWD/$new" "$samples" 100 | grep -E "Rendering|Saved [a-z_]*-|Error|line " || true

have="$(find "$new" -name '*.webp' | wc -l | tr -d ' ')"
need="$(find src/Mruk.App/Frames/kasztan -name '*.webp' | wc -l | tr -d ' ')"
[ "$have" -ge "$need" ] || { echo "Only $have of $need pictures are finished. The app still uses the old ones. Run this again to continue."; exit 1; }
mv "$new"/*.webp src/Mruk.App/Frames/kasztan/
rmdir "$new"
echo "Done. Start the app again to see them."
