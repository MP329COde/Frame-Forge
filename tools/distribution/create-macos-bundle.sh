#!/bin/bash
set -euo pipefail

if [[ $# -ne 2 || $2 != *.app ]]; then
  echo "Usage: bash tools/distribution/create-macos-bundle.sh <publication-osx> <destination.app>" >&2
  exit 2
fi

source_dir=$1
bundle=$2
if [[ ! -x "$source_dir/FrameForge.Desktop" || ! -f "$source_dir/FrameForge.Desktop.dll" ]]; then
  echo "Publication Desktop macOS introuvable ou incomplète." >&2
  exit 1
fi
if [[ $(file -b "$source_dir/FrameForge.Desktop") != *Mach-O*executable* ]]; then
  echo "L'exécutable fourni n'est pas une publication macOS." >&2
  exit 1
fi
source_dir=$(cd "$source_dir" && pwd -P)
bundle_parent=$(cd "$(dirname "$bundle")" && pwd -P)
if [[ "$bundle_parent/" == "$source_dir/"* ]]; then
  echo "La destination ne peut pas se trouver dans la publication." >&2
  exit 1
fi
bundle="$bundle_parent/$(basename "$bundle")"
if [[ -e "$bundle" || -L "$bundle" ]]; then
  echo "La destination existe déjà : $bundle" >&2
  exit 1
fi

mkdir "$bundle"
trap 'rm -rf "$bundle"' ERR
version=${FRAMEFORGE_VERSION:-0.1.0}
if [[ ! $version =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]]; then
  echo "FRAMEFORGE_VERSION doit avoir la forme X.Y.Z." >&2
  exit 2
fi
repo_root=$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd -P)
mkdir -p "$bundle/Contents/MacOS" "$bundle/Contents/Resources"
cp -R "$source_dir/." "$bundle/Contents/MacOS/"
# Icône : jeu d'icônes dérivé de design/FrameForgeAppIcon.png (256 px), sans agrandissement.
iconset=$(mktemp -d)/FrameForge.iconset
mkdir -p "$iconset"
for size in 16 32 64 128 256; do
  sips -z $size $size "$repo_root/design/FrameForgeAppIcon.png" --out "$iconset/icon_${size}x${size}.png" >/dev/null
done
cp "$iconset/icon_32x32.png" "$iconset/icon_16x16@2x.png"
cp "$iconset/icon_64x64.png" "$iconset/icon_32x32@2x.png"
cp "$iconset/icon_256x256.png" "$iconset/icon_128x128@2x.png"
rm "$iconset/icon_64x64.png"
iconutil -c icns "$iconset" -o "$bundle/Contents/Resources/FrameForge.icns"
rm -rf "$(dirname "$iconset")"
cat > "$bundle/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleDevelopmentRegion</key><string>fr</string>
  <key>CFBundleExecutable</key><string>FrameForge.Desktop</string>
  <key>CFBundleIdentifier</key><string>local.frameforge.desktop.preparation</string>
  <key>CFBundleName</key><string>FrameForge</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleShortVersionString</key><string>$version</string>
  <key>CFBundleVersion</key><string>$version</string>
  <key>CFBundleIconFile</key><string>FrameForge</string>
  <key>LSMinimumSystemVersion</key><string>12.0</string>
  <key>NSHighResolutionCapable</key><true/>
</dict>
</plist>
PLIST
trap - ERR
