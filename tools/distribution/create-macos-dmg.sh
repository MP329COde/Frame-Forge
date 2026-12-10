#!/bin/bash
# Crée une image disque .dmg contenant FrameForge.app et un lien vers Applications.
# L'application n'est ni signée ni notariée : macOS demandera une confirmation au premier lancement.
set -euo pipefail

if [[ $# -ne 2 || $2 != *.dmg ]]; then
  echo "Usage: bash tools/distribution/create-macos-dmg.sh <publication-osx> <destination.dmg>" >&2
  exit 2
fi

here=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd -P)
dmg=$2
if [[ -e "$dmg" || -L "$dmg" ]]; then
  echo "La destination existe déjà : $dmg" >&2
  exit 1
fi

staging=$(mktemp -d)
trap 'rm -rf "$staging"' EXIT
bash "$here/create-macos-bundle.sh" "$1" "$staging/FrameForge.app"
ln -s /Applications "$staging/Applications"
hdiutil create -quiet -volname "FrameForge" -srcfolder "$staging" -fs HFS+ -format UDZO "$dmg"
shasum -a 256 "$dmg" | sed "s|  .*|  $(basename "$dmg")|" > "$dmg.sha256"
echo "Image créée : $dmg"
