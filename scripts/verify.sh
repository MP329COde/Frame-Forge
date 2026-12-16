#!/usr/bin/env bash
# Vérification locale complète, identique à la CI : restauration, compilation,
# tests .NET, format, site généré et tests JavaScript. Aucun accès réseau
# hors restauration NuGet ; aucune publication.
set -euo pipefail
cd "$(dirname "$0")/.."

site_dir="$(mktemp -d)"
trap 'rm -rf "$site_dir"' EXIT

dotnet restore FrameForge.sln
dotnet build FrameForge.sln --no-restore
dotnet test FrameForge.sln --no-build --no-restore
dotnet format FrameForge.sln --verify-no-changes --no-restore
dotnet run --no-build --no-restore --project src/FrameForge.Site -- --output "$site_dir/site"
node tests/FrameForge.Site.Tests/catalogue.test.js "$site_dir/site/assets/site.js"
node tests/FrameForge.Site.Tests/composer.test.js "$site_dir/site"
python3 scripts/validate_catalog_links.py
echo "Vérification complète réussie."
