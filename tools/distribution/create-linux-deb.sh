#!/bin/bash
# Crée un paquet .deb (Desktop + CLI autonomes) à partir de deux publications Linux.
# Usage : create-linux-deb.sh <publication-desktop> <publication-cli> <amd64|arm64> <destination.deb>
# Le paquet n'est pas signé. Variable optionnelle : FRAMEFORGE_VERSION (X.Y.Z, défaut 0.1.0).
set -euo pipefail

if [[ $# -ne 4 || $4 != *.deb || ( $3 != amd64 && $3 != arm64 ) ]]; then
  echo "Usage: bash tools/distribution/create-linux-deb.sh <publication-desktop> <publication-cli> <amd64|arm64> <destination.deb>" >&2
  exit 2
fi
desktop=$1 cli=$2 arch=$3 output=$4
version=${FRAMEFORGE_VERSION:-0.1.0}
if [[ ! $version =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]]; then
  echo "FRAMEFORGE_VERSION doit avoir la forme X.Y.Z." >&2
  exit 2
fi
if [[ ! -x "$desktop/FrameForge.Desktop" || ! -x "$cli/frameforge" ]]; then
  echo "Publications Desktop ou CLI introuvables ou incomplètes." >&2
  exit 1
fi
if [[ -e "$output" || -L "$output" ]]; then
  echo "La destination existe déjà : $output" >&2
  exit 1
fi
repo_root=$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd -P)

root=$(mktemp -d)
trap 'rm -rf "$root"' EXIT
install -d "$root/opt/frameforge/desktop" "$root/opt/frameforge/cli" "$root/usr/bin" \
  "$root/usr/share/applications" "$root/usr/share/icons/hicolor/256x256/apps" "$root/DEBIAN"
cp -R "$desktop/." "$root/opt/frameforge/desktop/"
cp -R "$cli/." "$root/opt/frameforge/cli/"
ln -s /opt/frameforge/desktop/FrameForge.Desktop "$root/usr/bin/frameforge-desktop"
ln -s /opt/frameforge/cli/frameforge "$root/usr/bin/frameforge"
install -m 0644 "$repo_root/design/FrameForgeAppIcon.png" "$root/usr/share/icons/hicolor/256x256/apps/frameforge.png"
cat > "$root/usr/share/applications/frameforge.desktop" <<DESKTOP
[Desktop Entry]
Type=Application
Name=FrameForge
Comment=Créer des projets et gérer outils, dépendances et services locaux
Exec=/opt/frameforge/desktop/FrameForge.Desktop
Icon=frameforge
Terminal=false
Categories=Development;
DESKTOP
size_kb=$(du -sk "$root/opt" | cut -f1)
cat > "$root/DEBIAN/control" <<CONTROL
Package: frameforge
Version: $version
Section: devel
Priority: optional
Architecture: $arch
Installed-Size: $size_kb
Depends: libc6, libx11-6, libice6, libsm6, libfontconfig1
Maintainer: Équipe FrameForge <noreply@frameforge.invalid>
Description: Boîte à outils pour créer des projets de développement
 Application de bureau et CLI FrameForge : catalogue de frameworks, génération
 de projets, outils, dépendances et services locaux. Aucune télémétrie.
CONTROL
find "$root/opt" -type d -exec chmod 0755 {} +
dpkg-deb --build --root-owner-group "$root" "$output" >/dev/null
sha256sum "$output" | sed "s|  .*|  $(basename "$output")|" > "$output.sha256"
echo "Paquet créé : $output"
