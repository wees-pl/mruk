#!/bin/bash
# Renders the ghosts' pictures again with Blender (4.2 or newer), using the graphics card.
# Usage: scripts/render-ghosts.sh [ognik|zjawa|piksel|all] [samples]
# More samples are cleaner and slower. Default: all three, 128.
# You can stop it with Ctrl+C and run it again: finished pictures are kept.
set -euo pipefail
cd "$(dirname "$0")/.."
case "${1:-all}" in all) who="ognik zjawa piksel" ;; ognik|zjawa|piksel) who="$1" ;; *) echo "Usage: $0 [ognik|zjawa|piksel|all] [samples]"; exit 2 ;; esac
samples="${2:-128}"
blender="$(command -v blender || true)"
[ -n "$blender" ] || blender="/Applications/Blender.app/Contents/MacOS/Blender"
[ -x "$blender" ] || { echo "Blender was not found."; exit 1; }

for name in $who; do
  new="art/ghosts/new-frames/$name"
  mkdir -p "$new"
  echo "$name:"
  "$blender" -b --factory-startup -P art/ghosts/rig.py -- "$name" "$PWD/$new" "$samples" 100 | grep -E "Rendering|Saved [a-z_]*-|Error|line " || true

  have="$(find "$new" -name '*.webp' | wc -l | tr -d ' ')"
  [ "$have" -ge 354 ] || { echo "Only $have of 354 pictures of $name are finished. The app still uses the old ones. Run this again to continue."; exit 1; }
  mkdir -p "src/Mruk.App/Frames/$name"
  mv "$new"/*.webp "src/Mruk.App/Frames/$name/"
  rmdir "$new"
done
rmdir art/ghosts/new-frames 2>/dev/null || true
echo "Done. Quit MRUK and install it again to see them."
