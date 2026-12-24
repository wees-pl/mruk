#!/bin/bash
# Builds MRUK.app into ~/Applications. Add --login to start it when you log in, --no-login to stop that.
set -euo pipefail
cd "$(dirname "$0")/.."

id="local.mruk.robot"
app="$HOME/Applications/MRUK.app"
agent="$HOME/Library/LaunchAgents/$id.plist"
rid="osx-$([ "$(uname -m)" = arm64 ] && echo arm64 || echo x64)"

case "${1:-}" in ""|--login|--no-login) ;; *) echo "Usage: $0 [--login|--no-login]"; exit 2 ;; esac

if [ "${1:-}" = --no-login ]; then
  rm -f "$agent"
  echo "MRUK will no longer start at login."
  exit 0
fi

if pgrep -x Mruk.App >/dev/null; then
  echo "MRUK is running. Right-click it, choose Quit, then run this again."
  exit 1
fi

build="$(mktemp -d)"
trap 'rm -rf "$build"' EXIT
dotnet publish src/Mruk.App -c Release -r "$rid" --self-contained -o "$build/out" \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none

mkdir -p "$build/MRUK.app/Contents/MacOS" "$build/MRUK.app/Contents/Resources"
cp art/icon/MRUK.icns "$build/MRUK.app/Contents/Resources/MRUK.icns"
cp "$build/out/Mruk.App" "$build/MRUK.app/Contents/MacOS/Mruk.App"
cat > "$build/MRUK.app/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleIdentifier</key><string>$id</string>
  <key>CFBundleName</key><string>MRUK</string>
  <key>CFBundleExecutable</key><string>Mruk.App</string>
  <key>CFBundleIconFile</key><string>MRUK</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleShortVersionString</key><string>1.2</string>
  <key>CFBundleVersion</key><string>3</string>
  <key>LSUIElement</key><true/>
  <key>NSAppleEventsUsageDescription</key><string>MRUK brings the Terminal window of a Claude Code session to the front.</string>
  <key>NSHighResolutionCapable</key><true/>
</dict>
</plist>
PLIST
codesign --force --sign - "$build/MRUK.app"

mkdir -p "$HOME/Applications"
rm -rf "$app"
mv "$build/MRUK.app" "$app"
# Finder keeps the old icon until the app is touched.
touch "$app"
echo "Installed $app"

if [ "${1:-}" = --login ]; then
  mkdir -p "$(dirname "$agent")"
  cat > "$agent" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>Label</key><string>$id</string>
  <key>ProgramArguments</key>
  <array><string>/usr/bin/open</string><string>$app</string></array>
  <key>RunAtLoad</key><true/>
</dict>
</plist>
PLIST
  echo "MRUK will start when you log in."
fi

open "$app"
