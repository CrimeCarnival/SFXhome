#!/bin/bash
# Optional argument is a closed, single-root benchmark index. Only its temporary copy is modified.
set -euo pipefail
base="$(cd "$(dirname "$0")/.." && pwd)"
work="$(mktemp -d "${TMPDIR:-/private/tmp}/SFXhomeIndex.XXXXXXXX")"
echo "$work"
cp "$base"/Sources/{Studio*,Library*,Audio,Audition,Media}.swift "$base/Tests/LibraryChecks.swift" "$work/"
swiftc -swift-version 5 -O -whole-module-optimization -module-cache-path "$work/modules" -parse-as-library "$work"/*.swift -o "$work/check"
if [[ $# == 0 ]]; then
    "$work/check" "$work"
else
    count="$(python3 - "$1" "$work/Offline.sqlite3" <<'PY'
from pathlib import Path
from uuid import uuid4
import sqlite3, sys
source = sqlite3.connect(Path(sys.argv[1]).resolve().as_uri() + '?mode=ro', uri=True)
target = Path(sys.argv[2])
target.touch(mode=0o600, exist_ok=False)
copy = sqlite3.connect(str(target))
source.backup(copy)
source.close()
[(old,)] = copy.execute("SELECT path FROM sources WHERE single=0").fetchall()
new = '/Volumes/SFXhome-Offline-' + uuid4().hex + '/' + Path(old).name
assert not Path(new).exists()
with copy:
    for table, cols in [('sources',['path']),('folders',['path']),('media',['path','parent','phrase'])]:
        for column in cols:
            change = (old.lower(),new.lower()) if column == 'phrase' else (old,new)
            copy.execute(f'UPDATE {table} SET {column}=replace({column},?,?)',change)
print(copy.execute('SELECT COUNT(*) FROM media WHERE live=1').fetchone()[0])
copy.close()
PY
)"
    "$work/check" "$work" "$count"
fi
