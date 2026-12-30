#!/bin/bash
# Extended tests require FFmpeg for fixture creation and a local macOS media session.
set -euo pipefail
base="$(cd "$(dirname "$0")/.." && pwd)"
caseDir="$(mktemp -d "${TMPDIR:-/private/tmp}/SFXhomeMedia.XXXXXXXX")"
echo "$caseDir"
bash "$base/Tests/media-fixtures.sh" "$caseDir/Media"
cp "$base/Sources/Audio.swift" "$base/Sources/Media.swift" "$base/Tests/MediaChecks.swift" "$caseDir/"
swiftc -swift-version 5 -O -module-cache-path "$caseDir/modules" -parse-as-library "$caseDir"/*.swift -o "$caseDir/check-media"
"$caseDir/check-media" "$caseDir" "$caseDir/Media"
if [[ "${1:-}" == "--play" ]]; then
    cp "$base/Sources"/{Studio*,Audition,Library*}.swift "$base/Tests/PlaybackChecks.swift" "$caseDir/"
    swiftc -swift-version 5 -O -module-cache-path "$caseDir/modules" -parse-as-library \
        "$caseDir"/{Audio,Media,Audition,Studio*,Library*,PlaybackChecks}.swift -o "$caseDir/check-playback"
    "$caseDir/check-playback" "$caseDir/Media"
fi
