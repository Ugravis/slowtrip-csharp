#!/usr/bin/env bash
# Builds the application icons from Assets/Icon/slowtrip.svg (macOS only: sips, iconutil).
# Outputs are committed, so a normal build does not need this script.
#   slowtrip.ico  Windows executable   slowtrip.icns  macOS bundle   slowtrip.png  window icon
set -euo pipefail
cd "$(dirname "$0")/../src/Slowtrip.App/Assets/Icon"
tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT

png() { sips -s format png -z "$2" "$2" "$1" --out "$3" >/dev/null; }

sips -s format png slowtrip.svg --out "$tmp/full.png" >/dev/null
png "$tmp/full.png" 256 slowtrip.png

for size in 16 24 32 48 64 128 256; do png "$tmp/full.png" "$size" "$tmp/$size.png"; done
python3 - "$tmp" slowtrip.ico <<'PY'
import pathlib, struct, sys
images = [(s, pathlib.Path(sys.argv[1], f"{s}.png").read_bytes()) for s in (16, 24, 32, 48, 64, 128, 256)]
offset = 6 + 16 * len(images)
header, body = struct.pack("<HHH", 0, 1, len(images)), b""
for size, data in images:
    header += struct.pack("<BBBBHHII", size % 256, size % 256, 0, 0, 1, 32, len(data), offset + len(body))
    body += data
pathlib.Path(sys.argv[2]).write_bytes(header + body)
PY

# macOS icons keep a transparent margin: 824 px of artwork on a 1024 px canvas.
sed -e 's|\(<svg [^>]*>\)|\1<g transform="translate(100 100) scale(0.8046875)">|' -e 's|</svg>|</g></svg>|' slowtrip.svg > "$tmp/mac.svg"
sips -s format png "$tmp/mac.svg" --out "$tmp/mac.png" >/dev/null
mkdir "$tmp/slowtrip.iconset"
for size in 16 32 128 256 512; do
  png "$tmp/mac.png" "$size" "$tmp/slowtrip.iconset/icon_${size}x${size}.png"
  png "$tmp/mac.png" "$((size * 2))" "$tmp/slowtrip.iconset/icon_${size}x${size}@2x.png"
done
iconutil -c icns "$tmp/slowtrip.iconset" -o slowtrip.icns
