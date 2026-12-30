#!/bin/bash
# Optional arguments are two or more readable media paths. No audio output or changes to the library.
set -euo pipefail
base="$(cd "$(dirname "$0")/.." && pwd)"
work="$(mktemp -d "${TMPDIR:-/private/tmp}/SFXhomeWaves.XXXXXXXX")"
echo "$work"
if [[ $# == 0 ]]; then
    python3 "$base/Tests/fixtures.py" "$work/Originals"
    set -- "$work"/Originals/*.wav "$work"/Formats/*aiff
fi
python3 - "$work/inputs.json" "$@" <<'PY'
import json, sys
from pathlib import Path
paths = [str(Path(p).resolve(strict=True)) for p in sys.argv[2:]]
if len(set(paths)) < 2:
    raise SystemExit("请提供至少两个不同文件，或不传参数以使用合成样本。")
with open(sys.argv[1], 'x') as f:
    json.dump(paths, f)
PY
cp "$base"/Sources/{Studio*,Library*,Audio,Audition,Media}.swift "$base"/Tests/{WaveChecks,LoadTiming}.swift "$work/"
swiftc -swift-version 5 -O -whole-module-optimization -module-cache-path "$work/modules" -parse-as-library \
    "$work"/{Audio,Media,Audition,LoadTiming}.swift -o "$work/timing"
"$work/timing" "$work/inputs.json" --deferred
swiftc -swift-version 5 -O -whole-module-optimization -module-cache-path "$work/modules" -parse-as-library \
    "$work"/{Studio*,Library*,Audio,Media,Audition,WaveChecks}.swift -o "$work/wave"
"$work/wave" "$work" "$work/inputs.json"
