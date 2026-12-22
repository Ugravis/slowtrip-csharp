#!/usr/bin/env bash
# Wraps a published osx-arm64 build into slowtrip.app, ad-hoc signed (not notarized).
# Usage: package-macos.sh <publish-dir> <version> <output-dir>
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
publish="$1" version="$2" app="$3/slowtrip.app"
if [[ -e "$app" ]]; then
  echo "$app already exists" >&2
  exit 1
fi

mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
cp "$publish/slowtrip" "$publish"/*.dylib "$app/Contents/MacOS/"
cp -R "$publish/licenses" "$app/Contents/Resources/"
cp "$root/src/Slowtrip.App/Assets/Icon/slowtrip.icns" "$app/Contents/Resources/"
# Apple only accepts numeric versions: 0.1.0-rc.1 becomes 0.1.0.
sed "s/@SHORT_VERSION@/${version%%-*}/g" "$root/src/Slowtrip.App/Packaging/Info.plist" > "$app/Contents/Info.plist"

codesign --force --sign - "$app"/Contents/MacOS/*.dylib
codesign --force --sign - "$app"
codesign --verify --strict --deep "$app"
