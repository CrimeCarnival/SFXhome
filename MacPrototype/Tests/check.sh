#!/bin/bash
set -euo pipefail
base="$(cd "$(dirname "$0")/.." && pwd)"
caseDir="$(mktemp -d "${TMPDIR:-/private/tmp}/SFXhomeChecks.XXXXXXXX")"
echo "$caseDir"
python3 "$base/Tests/fixtures.py" "$caseDir/Originals"
cp "$base/Sources/Audio.swift" "$base/Sources/Media.swift" "$base/Sources/Audition.swift" "$base/Tests/Checks.swift" "$caseDir/"
swiftc -swift-version 5 -O -module-cache-path "$caseDir/modules" -parse-as-library "$caseDir"/*.swift -o "$caseDir/check"
"$caseDir/check" "$caseDir" save
"$caseDir/check" "$caseDir" reopen
if [[ "${1:-}" == "--play" ]]; then
    "$caseDir/check" "$caseDir" play
fi
