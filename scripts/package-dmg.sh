#!/usr/bin/env bash
# Wraps slowtrip.app into a disk image with a shortcut to Applications.
# Usage: package-dmg.sh <slowtrip.app> <output.dmg>
set -euo pipefail
stage="$(mktemp -d)"
trap 'rm -rf "$stage"' EXIT
ditto "$1" "$stage/slowtrip.app"
ln -s /Applications "$stage/Applications"
# hdiutil sometimes reports "Resource busy" on CI runners: retry.
for attempt in 1 2 3; do
  if hdiutil create -quiet -volname slowtrip -srcfolder "$stage" -format UDZO -ov "$2"; then
    exit 0
  fi
  sleep $((attempt * 5))
done
exit 1
