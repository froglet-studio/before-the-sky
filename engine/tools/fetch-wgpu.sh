#!/usr/bin/env bash
# Linux twin of fetch-wgpu.ps1 (cloud sessions and Linux CI): the same pinned release, checked the same way.
#   engine/tools/fetch-wgpu.sh
# A machine with no GPU can draw with Mesa's software Vulkan: sudo apt-get install mesa-vulkan-drivers
set -euo pipefail
VERSION=v29.0.0.0
ZIP=wgpu-linux-x86_64-release.zip
SHA=cf614af80f23c6364a13f6569e7ae4ca7367ebf6062e3d3d6e80e205264636b4
OUT="$(cd "$(dirname "$0")/.." && pwd)/native/linux-x64"
if [[ -f "$OUT/libwgpu_native.so" && "$(cat "$OUT/VERSION" 2>/dev/null)" == "$VERSION" ]]; then
  echo "wgpu-native $VERSION already in $OUT"; exit 0
fi
TMP="$(mktemp -d)"; trap 'rm -rf "$TMP"' EXIT
curl -fsSL -o "$TMP/$ZIP" "https://github.com/gfx-rs/wgpu-native/releases/download/$VERSION/$ZIP"
echo "$SHA  $TMP/$ZIP" | sha256sum -c --quiet
unzip -q "$TMP/$ZIP" -d "$TMP/x"
mkdir -p "$OUT"
cp "$TMP/x/lib/libwgpu_native.so" "$OUT/"
rm -rf "$OUT/include" && cp -r "$TMP/x/include/webgpu" "$OUT/include"
echo "$VERSION" > "$OUT/VERSION"
echo "wgpu-native $VERSION -> $OUT"
