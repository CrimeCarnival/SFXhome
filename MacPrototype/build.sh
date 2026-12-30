#!/bin/bash
# Run with bash MacPrototype/build.sh [new output directory]
set -euo pipefail
base="$(cd "$(dirname "$0")" && pwd)"
work="$(mktemp -d "${TMPDIR:-/private/tmp}/SFXhomeBuild.XXXXXXXX")"
out="${1:-$base/../output/macOS/$(date +%Y%m%d-%H%M%S)}"
app="$work/SFXhome.app"
if [[ -e "$out/SFXhome.app" || -e "$out/SFXhome.zip" ]]; then
    echo "目标已存在，请指定新的构建目录。" >&2
    exit 1
fi
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources" "$out"
cp "$base/Info.plist" "$app/Contents/"
if [[ -f "$base/../CSharp-WPF/image/icon.ico" ]]; then
    sips -s format icns "$base/../CSharp-WPF/image/icon.ico" --out "$app/Contents/Resources/SFXhome.icns" >/dev/null
fi
cp "$base"/Sources/*.swift "$work/"
# Compile a stable snapshot even when the workspace is on SMB.
for arch in x86_64 arm64; do
    swiftc -swift-version 5 -target "$arch-apple-macos13" -parse-as-library -O -whole-module-optimization \
        -module-cache-path "$work/modules" "$work"/*.swift -o "$work/SFXhome-$arch"
done
lipo -create "$work/SFXhome-x86_64" "$work/SFXhome-arm64" -output "$app/Contents/MacOS/SFXhome"
codesign --force --sign - --timestamp=none "$app"
codesign --verify --strict "$app"
ditto -c -k --keepParent "$app" "$out/SFXhome.zip"
# Avoid ditto's hidden .BC.T_* staging files on shared volumes.
cp -R -X -n "$app" "$out/SFXhome.app"
diff -rq "$app" "$out/SFXhome.app"
# SMB can briefly expose stale extended attributes immediately after a copy.
if ! codesign --verify --strict "$out/SFXhome.app" 2>/dev/null; then
    sleep 3
    codesign --verify --strict "$out/SFXhome.app"
fi
printf '已生成 %s\n' "$out/SFXhome.app"
