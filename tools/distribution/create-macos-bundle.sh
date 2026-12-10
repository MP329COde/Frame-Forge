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
mkdir -p "$bundle/Contents/MacOS"
cp -R "$source_dir/." "$bundle/Contents/MacOS/"
cat > "$bundle/Contents/Info.plist" <<'PLIST'
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleDevelopmentRegion</key><string>fr</string>
  <key>CFBundleExecutable</key><string>FrameForge.Desktop</string>
  <key>CFBundleIdentifier</key><string>local.frameforge.desktop.preparation</string>
  <key>CFBundleName</key><string>FrameForge</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleShortVersionString</key><string>1.0</string>
  <key>CFBundleVersion</key><string>1</string>
  <key>NSHighResolutionCapable</key><true/>
</dict>
</plist>
PLIST
trap - ERR
