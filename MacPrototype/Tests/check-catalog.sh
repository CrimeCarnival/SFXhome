#!/bin/bash
set -euo pipefail
base="$(cd "$(dirname "$0")/.." && pwd)"
location="${1:-$HOME/Library/Application Support/SFXhome-Mac}"
work="$(mktemp -d "${TMPDIR:-/private/tmp}/SFXhomeStyle.XXXXXXXX")"
echo "$work"
cp "$base"/Sources/{Audio,Media,Library*}.swift "$base/Tests/CatalogChecks.swift" "$work/"
swiftc -swift-version 5 -O -whole-module-optimization -parse-as-library -module-cache-path "$work/modules" "$work"/*.swift -o "$work/check"
"$work/check" "$location"
catalog="$location/Catalog-v2.sqlite3"
if [[ ! -e "$catalog" ]]; then catalog="$location/Catalog-v1.sqlite3"; fi
python3 -B "$base/Tests/check-agent.py" "$catalog"
python3 -B "$base/Tests/check-effects.py"
