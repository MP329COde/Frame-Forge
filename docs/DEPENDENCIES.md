# Inventaire des dépendances et licences

État de l’inspection : **9 décembre 2026**. Ce document consigne les
dépendances visibles dans les projets et les manifestes de compilation locaux,
les licences indiquées par les métadonnées publiques des paquets et les
attributions à conserver. Il ne constitue ni un avis juridique ni une
autorisation de distribution.

## Périmètre et méthode

- Sources locales examinées : `Directory.Packages.props`, les fichiers `.csproj`,
  les `project.assets.json` restaurés et les fichiers `.deps.json` déjà présents
  dans `bin/`. Aucun fichier source, secret ou donnée privée n’a été envoyé à un
  service ; seules des références publiques de paquets et de versions ont été
  consultées.
- Les marques **D** et **T** signifient respectivement référence directe dans
  le projet produit concerné et dépendance transitive de son graphe résolu.
  Les projets sont **CLI**, **Desktop** et **Serveur**. « Debug » indique qu’il
  s’agit du manifeste Debug disponible, et non d’une version de production
  validée.
- La CLI possède un graphe de publication Release visible dans
  `src/FrameForge.Cli/bin/Release/net10.0/publish/frameforge.deps.json`.
  Le Desktop et le Serveur ne disposent ici que de manifestes Debug. Le site
  statique ne résout aucun paquet NuGet tiers dans son projet propre.
- Les identifiants de licence ci-dessous sont ceux des métadonnées NuGet
  publiées (`<license type="expression">`), sauf mention « fichier », qui
  désigne le fichier de licence annoncé dans le paquet. Chaque identifiant
  renvoie à la fiche NuGet correspondant à la version observée ; cette fiche
  permet de retrouver les métadonnées du paquet, pas nécessairement les
  licences distinctes de chaque composant natif qu’il embarque.
- Les versions indiquées décrivent les sorties présentes, pas une promesse de
  stabilité. Toute mise à jour des références ou toute publication d’un autre
  RID exige de régénérer et de revérifier l’inventaire.

## NuGet dans les graphes d’exécution observés

Les paquets ci-dessous apparaissent dans le graphe `.deps.json` de la surface
indiquée. Les paquets de plateforme natifs sont mentionnés pour les RID présents
dans ce graphe ; ils ne sont pas tous chargés par chaque système.

### MIT — métadonnées NuGet

| Paquet et version | Rôle et surface observée |
|---|---|
| [Spectre.Console 0.57.2](https://www.nuget.org/packages/Spectre.Console/0.57.2) | D — CLI |
| [System.CommandLine 3.0.0](https://www.nuget.org/packages/System.CommandLine/3.0.0) | D — CLI |
| [Spectre.Console.Ansi 0.57.2](https://www.nuget.org/packages/Spectre.Console.Ansi/0.57.2) | T — CLI |
| [Avalonia 12.2.1](https://www.nuget.org/packages/Avalonia/12.2.1) | D — Desktop (Debug) |
| [Avalonia.Desktop 12.2.1](https://www.nuget.org/packages/Avalonia.Desktop/12.2.1) | D — Desktop (Debug) |
| [Avalonia.Fonts.Inter 12.2.1](https://www.nuget.org/packages/Avalonia.Fonts.Inter/12.2.1) | D — Desktop (Debug) ; voir aussi « Polices » |
| [Avalonia.Themes.Fluent2 12.2.1](https://www.nuget.org/packages/Avalonia.Themes.Fluent2/12.2.1) | D — Desktop (Debug) |
| [CommunityToolkit.Mvvm 8.4.2](https://www.nuget.org/packages/CommunityToolkit.Mvvm/8.4.2) | D — Desktop (Debug) |
| [Svg.Controls.Avalonia 12.0.0](https://www.nuget.org/packages/Svg.Controls.Avalonia/12.0.0) | D — Desktop (Debug) |
| [Avalonia.FreeDesktop 12.2.1](https://www.nuget.org/packages/Avalonia.FreeDesktop/12.2.1) | T — Desktop (Debug) |
| [Avalonia.FreeDesktop.AtSpi 12.2.1](https://www.nuget.org/packages/Avalonia.FreeDesktop.AtSpi/12.2.1) | T — Desktop (Debug) |
| [Avalonia.HarfBuzz 12.2.1](https://www.nuget.org/packages/Avalonia.HarfBuzz/12.2.1) | T — Desktop (Debug) |
| [Avalonia.Native 12.2.1](https://www.nuget.org/packages/Avalonia.Native/12.2.1) | T — Desktop (Debug) |
| [Avalonia.Remote.Protocol 12.2.1](https://www.nuget.org/packages/Avalonia.Remote.Protocol/12.2.1) | T — Desktop (Debug) |
| [Avalonia.Skia 12.2.1](https://www.nuget.org/packages/Avalonia.Skia/12.2.1) | T — Desktop (Debug) |
| [Avalonia.Win32 12.2.1](https://www.nuget.org/packages/Avalonia.Win32/12.2.1) | T — Desktop (Debug) |
| [Avalonia.X11 12.2.1](https://www.nuget.org/packages/Avalonia.X11/12.2.1) | T — Desktop (Debug) |
| [ExCSS 4.3.1](https://www.nuget.org/packages/ExCSS/4.3.1) | T — Desktop (Debug) |
| [HarfBuzzSharp 8.3.1.3](https://www.nuget.org/packages/HarfBuzzSharp/8.3.1.3) | T — Desktop (Debug) |
| [HarfBuzzSharp.NativeAssets.Linux 8.3.1.3](https://www.nuget.org/packages/HarfBuzzSharp.NativeAssets.Linux/8.3.1.3) | T — Desktop (Debug) |
| [HarfBuzzSharp.NativeAssets.macOS 8.3.1.3](https://www.nuget.org/packages/HarfBuzzSharp.NativeAssets.macOS/8.3.1.3) | T — Desktop (Debug) |
| [HarfBuzzSharp.NativeAssets.Win32 8.3.1.3](https://www.nuget.org/packages/HarfBuzzSharp.NativeAssets.Win32/8.3.1.3) | T — Desktop (Debug) |
| [MicroCom.Runtime 0.11.7](https://www.nuget.org/packages/MicroCom.Runtime/0.11.7) | T — Desktop (Debug) |
| [Microsoft.Data.Sqlite 10.0.16](https://www.nuget.org/packages/Microsoft.Data.Sqlite/10.0.16) | T — CLI et Desktop (Debug) |
| [Microsoft.Data.Sqlite.Core 10.0.16](https://www.nuget.org/packages/Microsoft.Data.Sqlite.Core/10.0.16) | T — CLI, Desktop (Debug), Serveur (Debug) |
| [Microsoft.Extensions.DependencyInjection.Abstractions 8.0.0](https://www.nuget.org/packages/Microsoft.Extensions.DependencyInjection.Abstractions/8.0.0) | T — Desktop (Debug) |
| [Microsoft.Extensions.Logging.Abstractions 8.0.0](https://www.nuget.org/packages/Microsoft.Extensions.Logging.Abstractions/8.0.0) | T — Desktop (Debug) |
| [Microsoft.IO.RecyclableMemoryStream 3.0.1](https://www.nuget.org/packages/Microsoft.IO.RecyclableMemoryStream/3.0.1) | T — Desktop (Debug) |
| [ShimSkiaSharp 4.0.0](https://www.nuget.org/packages/ShimSkiaSharp/4.0.0) | T — Desktop (Debug) |
| [SkiaSharp 3.119.4](https://www.nuget.org/packages/SkiaSharp/3.119.4) | T — Desktop (Debug) |
| [SkiaSharp.NativeAssets.Linux 3.119.4](https://www.nuget.org/packages/SkiaSharp.NativeAssets.Linux/3.119.4) | T — Desktop (Debug) |
| [SkiaSharp.NativeAssets.macOS 3.119.4](https://www.nuget.org/packages/SkiaSharp.NativeAssets.macOS/3.119.4) | T — Desktop (Debug) |
| [SkiaSharp.NativeAssets.Win32 3.119.4](https://www.nuget.org/packages/SkiaSharp.NativeAssets.Win32/3.119.4) | T — Desktop (Debug) |
| [Svg.Model 4.0.0](https://www.nuget.org/packages/Svg.Model/4.0.0) | T — Desktop (Debug) |
| [Svg.SceneGraph 4.0.0](https://www.nuget.org/packages/Svg.SceneGraph/4.0.0) | T — Desktop (Debug) |
| [Tmds.DBus.Protocol 0.94.1](https://www.nuget.org/packages/Tmds.DBus.Protocol/0.94.1) | T — Desktop (Debug) |
| [Microsoft.AspNetCore.OpenApi 10.0.16](https://www.nuget.org/packages/Microsoft.AspNetCore.OpenApi/10.0.16) | D — Serveur (Debug) |
| [Microsoft.Build.Framework 18.0.2](https://www.nuget.org/packages/Microsoft.Build.Framework/18.0.2) | T — Serveur (Debug) |
| [Microsoft.CodeAnalysis.Common 5.0.0](https://www.nuget.org/packages/Microsoft.CodeAnalysis.Common/5.0.0) | T — Serveur (Debug), chaîne d’outillage EF Design |
| [Microsoft.CodeAnalysis.CSharp 5.0.0](https://www.nuget.org/packages/Microsoft.CodeAnalysis.CSharp/5.0.0) | T — Serveur (Debug), chaîne d’outillage EF Design |
| [Microsoft.CodeAnalysis.CSharp.Workspaces 5.0.0](https://www.nuget.org/packages/Microsoft.CodeAnalysis.CSharp.Workspaces/5.0.0) | T — Serveur (Debug), chaîne d’outillage EF Design |
| [Microsoft.CodeAnalysis.Workspaces.Common 5.0.0](https://www.nuget.org/packages/Microsoft.CodeAnalysis.Workspaces.Common/5.0.0) | T — Serveur (Debug), chaîne d’outillage EF Design |
| [Microsoft.CodeAnalysis.Workspaces.MSBuild 5.0.0](https://www.nuget.org/packages/Microsoft.CodeAnalysis.Workspaces.MSBuild/5.0.0) | T — Serveur (Debug), chaîne d’outillage EF Design |
| [Humanizer.Core 2.14.1](https://www.nuget.org/packages/Humanizer.Core/2.14.1) | T — Serveur (Debug) |
| [Microsoft.EntityFrameworkCore 10.0.16](https://www.nuget.org/packages/Microsoft.EntityFrameworkCore/10.0.16) | T — Serveur (Debug) |
| [Microsoft.EntityFrameworkCore.Abstractions 10.0.16](https://www.nuget.org/packages/Microsoft.EntityFrameworkCore.Abstractions/10.0.16) | T — Serveur (Debug) |
| [Microsoft.EntityFrameworkCore.Design 10.0.16](https://www.nuget.org/packages/Microsoft.EntityFrameworkCore.Design/10.0.16) | D — Serveur (Debug), dépendance d’outillage déclarée `PrivateAssets=all` |
| [Microsoft.EntityFrameworkCore.Relational 10.0.16](https://www.nuget.org/packages/Microsoft.EntityFrameworkCore.Relational/10.0.16) | T — Serveur (Debug) |
| [Microsoft.EntityFrameworkCore.Sqlite 10.0.16](https://www.nuget.org/packages/Microsoft.EntityFrameworkCore.Sqlite/10.0.16) | D — Serveur (Debug) |
| [Microsoft.EntityFrameworkCore.Sqlite.Core 10.0.16](https://www.nuget.org/packages/Microsoft.EntityFrameworkCore.Sqlite.Core/10.0.16) | T — Serveur (Debug) |
| [Microsoft.Extensions.DependencyModel 10.0.16](https://www.nuget.org/packages/Microsoft.Extensions.DependencyModel/10.0.16) | T — Serveur (Debug) |
| [Microsoft.OpenApi 2.13.0](https://www.nuget.org/packages/Microsoft.OpenApi/2.13.0) | T — Serveur (Debug) |
| [Microsoft.VisualStudio.SolutionPersistence 1.0.52](https://www.nuget.org/packages/Microsoft.VisualStudio.SolutionPersistence/1.0.52) | T — Serveur (Debug), chaîne d’outillage EF Design |
| [Mono.TextTemplating 3.0.0](https://www.nuget.org/packages/Mono.TextTemplating/3.0.0) | T — Serveur (Debug), chaîne d’outillage EF Design |
| [Newtonsoft.Json 13.0.4](https://www.nuget.org/packages/Newtonsoft.Json/13.0.4) | T — Serveur (Debug) |
| [System.CodeDom 6.0.0](https://www.nuget.org/packages/System.CodeDom/6.0.0) | T — Serveur (Debug), chaîne d’outillage EF Design |
| [System.Composition 9.0.0](https://www.nuget.org/packages/System.Composition/9.0.0) | T — Serveur (Debug), chaîne d’outillage EF Design |
| [System.Composition.AttributedModel 9.0.0](https://www.nuget.org/packages/System.Composition.AttributedModel/9.0.0) | T — Serveur (Debug), chaîne d’outillage EF Design |
| [System.Composition.Convention 9.0.0](https://www.nuget.org/packages/System.Composition.Convention/9.0.0) | T — Serveur (Debug), chaîne d’outillage EF Design |
| [System.Composition.Hosting 9.0.0](https://www.nuget.org/packages/System.Composition.Hosting/9.0.0) | T — Serveur (Debug), chaîne d’outillage EF Design |
| [System.Composition.Runtime 9.0.0](https://www.nuget.org/packages/System.Composition.Runtime/9.0.0) | T — Serveur (Debug), chaîne d’outillage EF Design |
| [System.Composition.TypedParts 9.0.0](https://www.nuget.org/packages/System.Composition.TypedParts/9.0.0) | T — Serveur (Debug), chaîne d’outillage EF Design |
| [YamlDotNet 18.1.1](https://www.nuget.org/packages/YamlDotNet/18.1.1) | T — CLI, Desktop (Debug), Serveur (Debug) |

### Autres expressions NuGet et licence fournie dans le paquet

| Paquet et version | Licence publiée | Rôle et surface observée |
|---|---|---|
| [SQLitePCLRaw.bundle_e_sqlite3 2.1.14](https://www.nuget.org/packages/SQLitePCLRaw.bundle_e_sqlite3/2.1.14) | Apache-2.0 | D — Serveur ; T — CLI et Desktop (Debug) |
| [SQLitePCLRaw.core 2.1.14](https://www.nuget.org/packages/SQLitePCLRaw.core/2.1.14) | Apache-2.0 | T — CLI, Desktop (Debug), Serveur (Debug) |
| [SQLitePCLRaw.lib.e_sqlite3 2.1.14](https://www.nuget.org/packages/SQLitePCLRaw.lib.e_sqlite3/2.1.14) | Apache-2.0 | T — CLI, Desktop (Debug), Serveur (Debug) ; contient une bibliothèque SQLite native |
| [SQLitePCLRaw.provider.e_sqlite3 2.1.14](https://www.nuget.org/packages/SQLitePCLRaw.provider.e_sqlite3/2.1.14) | Apache-2.0 | T — CLI, Desktop (Debug), Serveur (Debug) |
| [Tomlyn 2.11.1](https://www.nuget.org/packages/Tomlyn/2.11.1) | BSD-2-Clause | T — CLI, Desktop (Debug), Serveur (Debug) |
| [Svg.Custom 4.0.0](https://www.nuget.org/packages/Svg.Custom/4.0.0) | MS-PL | T — Desktop (Debug) |
| [Npgsql.EntityFrameworkCore.PostgreSQL 10.0.4](https://www.nuget.org/packages/Npgsql.EntityFrameworkCore.PostgreSQL/10.0.4) | PostgreSQL License | D — Serveur (Debug) |
| [Npgsql 10.0.4](https://www.nuget.org/packages/Npgsql/10.0.4) | PostgreSQL License | T — Serveur (Debug) |
| [Avalonia.Angle.Windows.Natives 2.1.27548.20260419](https://www.nuget.org/packages/Avalonia.Angle.Windows.Natives/2.1.27548.20260419) | `license type="file"` : `LICENSE`, licence BSD à trois clauses du projet ANGLE | T — Desktop (Debug), binaire natif Windows |

Les obligations textuelles à respecter dans les copies distribuées sont celles
des licences complètes, pas seulement des identifiants SPDX : conserver les
notices et textes applicables (MIT, BSD et PostgreSQL), joindre le texte
Apache-2.0 et les notices pertinentes, respecter les conditions de la MS-PL,
et ne pas utiliser les noms des projets sous licence comme approbation. La
licence ANGLE du paquet ci-dessus exige également la reproduction de son avis
de droit d’auteur, des conditions et de l’exclusion de garantie dans les
documents ou éléments accompagnant la distribution binaire.

Textes de référence publics : [MIT](https://spdx.org/licenses/MIT.html),
[Apache-2.0](https://spdx.org/licenses/Apache-2.0.html),
[BSD-2-Clause](https://spdx.org/licenses/BSD-2-Clause.html),
[MS-PL](https://opensource.org/license/ms-pl-html),
[licence PostgreSQL](https://www.postgresql.org/about/licence/) et
[licence ANGLE du commit empaqueté](https://github.com/AvaloniaUI/angle/blob/1c89805903c1482166356d3b950d474973180e61/LICENSE).
Les versions effectivement applicables restent celles annoncées par chaque
paquet et par les composants natifs qu’il contient.

Les paquets SkiaSharp et HarfBuzzSharp concernés contiennent également des
fichiers `LICENSE.txt` et `THIRD-PARTY-NOTICES.txt` dans leurs archives NuGet
Linux/macOS ; les notices nomment notamment ANGLE et HarfBuzz. Les expressions
MIT publiées pour les paquets NuGet ne remplacent pas ces avis de composants.
Les fichiers de licence des archives ne sont pas présents dans le dossier
`publish` de la CLI observé. Il reste à déterminer et appliquer les notices
appropriées pour chaque paquet et RID avant distribution.

## Polices embarquées

- **Inter** est utilisé par le Desktop via
  [`Avalonia.Fonts.Inter 12.2.1`](https://www.nuget.org/packages/Avalonia.Fonts.Inter/12.2.1).
  L’expression MIT de la fiche NuGet couvre le paquet ; la police Inter
  incorporée relève séparément de la **SIL Open Font License 1.1 (OFL)**.
  Licence et notice amont vérifiées sur la
  [révision Inter `353b61b9f4430d5f420d56605a6e7993e0941470`](https://github.com/rsms/inter/blob/353b61b9f4430d5f420d56605a6e7993e0941470/LICENSE.txt).
- **IBM Plex Sans** (400, 500, 600) : fichiers TrueType originaux de
  [IBM/plex](https://github.com/IBM/plex/tree/ba3013d72a8419a22c758cc51c44e04ac7ea565b/packages/plex-sans/fonts/complete/ttf),
  © IBM Corp., SIL OFL 1.1 (nom réservé « Plex », police non modifiée), licence dans
  [`design/fonts/IBM-Plex-OFL.txt`](../design/fonts/IBM-Plex-OFL.txt) ; empreintes dans
  [`FONTS.md`](FONTS.md). Le paquet npm `@ibm/plex-sans` n'est pas utilisé.
- **JetBrains Mono Regular** est le fichier original
  `design/fonts/JetBrainsMono-Regular.ttf`, et non un paquet NuGet. Sa notice et
  l’OFL 1.1 sont dans [`design/fonts/OFL.txt`](../design/fonts/OFL.txt) ; la
  source est la
  [révision JetBrains Mono `19371302b95d218af43299bce79ddbddd0bc364d`](https://github.com/JetBrains/JetBrainsMono/blob/19371302b95d218af43299bce79ddbddd0bc364d/OFL.txt).
- `FrameForge.Desktop.csproj` embarque le TTF et copie `OFL.txt` en
  `Licenses/Fonts-OFL.txt` à côté des sorties de build et de publication. Les
  polices peuvent être redistribuées avec le logiciel, mais pas vendues seules ;
  toute police modifiée reste sous l’OFL et doit respecter ses règles de nom
  réservé et de notice. Les noms des auteurs ne doivent pas servir à promouvoir
  une version modifiée.
- Le générateur du site utilise des polices système de repli ; il n’embarque pas
  ces fichiers de police.

## SVG, icône et ressources

- `design/FrameForgeLogoDark.svg`, `FrameForgeLogoLight.svg` et
  `FrameForgeMark.svg` sont des tracés vectoriels intégrés au Desktop comme
  ressources Avalonia et au site comme ressources embarquées, puis copiés dans
  le site généré. Ils n’ont pas d’images, de polices distantes ni de liens
  externes intégrés. Le dépôt ne fournit toutefois pas de notice de création ni
  d’attribution par fichier : leur provenance et leur caractère entièrement
  original doivent être confirmés avant une distribution externe.
- `design/FrameForgeAppIcon.png` est ajouté au Desktop, mais ne comporte pas de
  notice de licence ou de provenance propre. Il semble représenter le même
  signe de marque ; cela ne suffit pas à établir les droits sur l’image.
- `design/tokens.json` et les ressources documentaires sont incorporés au code.
  Le dépôt contient une licence MIT générale au nom des contributeurs
  FrameForge ; aucune licence spécifique ni inventaire d’attributions n’est
  attaché aux ressources graphiques ci-dessus.
- Le dossier local `FrameForge desktop-project/` n’est pas utilisé comme entrée
  des projets de production observés. Sa maquette, ses fichiers SVG et son
  runtime embarqué ne sont pas couverts par cet inventaire et restent à exclure
  de toute distribution tant que leur provenance et leurs licences n’ont pas
  été examinées.

## À ne pas confondre avec les dépendances de FrameForge

### Outils et dépendances de test

Les projets `tests/*` référencent directement
[`Microsoft.NET.Test.Sdk 18.12.0`](https://www.nuget.org/packages/Microsoft.NET.Test.Sdk/18.12.0),
[`xunit 2.9.3`](https://www.nuget.org/packages/xunit/2.9.3),
[`xunit.runner.visualstudio 4.0.2`](https://www.nuget.org/packages/xunit.runner.visualstudio/4.0.2)
et, pour les tests Desktop,
[`Avalonia.Headless 12.2.1`](https://www.nuget.org/packages/Avalonia.Headless/12.2.1).
Leurs graphes et outils transitifs restent des dépendances de développement et
ne figurent pas dans les manifestes d’exécution CLI, Desktop et Serveur
inventoriés ci-dessus. Ils ne sont donc pas comptés comme paquets livrés par
FrameForge.

### Paquets et outils des projets générés

Les recettes et modules sont intégrés comme **données** dans FrameForge. Les
paquets listés ci-dessous sont des références que ces recettes écrivent dans
un projet utilisateur ou des outils que l’utilisateur installe séparément ;
leurs bibliothèques ne sont pas incluses dans le binaire FrameForge par ce seul
fait. Les licences et dépendances transitives de chaque projet produit
nécessitent un audit distinct, fondé sur son propre verrou et son artefact :

- Modules .NET : `Microsoft.EntityFrameworkCore.Sqlite 10.0.0`,
  `SQLitePCLRaw.bundle_e_sqlite3 2.1.14`,
  `Npgsql.EntityFrameworkCore.PostgreSQL 10.0.0`,
  `StackExchange.Redis 2.13.1`,
  `Microsoft.Extensions.Logging.Console 10.0.0`,
  `Microsoft.AspNetCore.Identity.EntityFrameworkCore 10.0.16` et
  `Microsoft.EntityFrameworkCore.Design 10.0.16`. Les modules ORM et identité
  indiquent également l’outil `dotnet-ef 10.0.16`, à installer séparément.
- Recettes .NET ASP.NET Core et Avalonia : elles invoquent les modèles
  `webapi` et `avalonia.app` du SDK ou des outils locaux ; la recette Avalonia
  n’épingle pas la version de son modèle. Les paquets créés par ces modèles
  doivent être relevés dans le projet résultant, ils ne sont pas un graphe
  NuGet de FrameForge.
- Recette FastAPI : `fastapi==0.166.0` et `uvicorn==0.56.0`. Les versions
  transitives ne sont pas verrouillées par cette recette.
- Recette Next.js : `next 16.5.1`, `react 19.3.1`, `react-dom 19.3.1`,
  `@types/node 24.19.4`, `@types/react 19.3.3`,
  `@types/react-dom 19.3.0` et `typescript 5.9.3`. Le verrou npm est créé
  lors de l’installation dans le projet généré, pas fourni par FrameForge.
- Recette React : le générateur externe `create-vite 9.4.0` est appelé lors de
  la génération ; ses fichiers et dépendances sont obtenus séparément. Ils ne
  constituent pas des dépendances d’exécution incorporées de FrameForge.
- Recette Tauri : le gabarit contient `tauri 2.13.0`,
  `tauri-build 2.8.0`, `serde_json 1.0.157` ainsi qu’un `Cargo.lock`.
  Ce dernier est aussi incorporé comme donnée de recette puis copié au projet
  généré ; les sources des dépendances Cargo sont téléchargées et compilées par
  l’utilisateur, et ne sont pas les bibliothèques de FrameForge.
- Module Tests généré : `Microsoft.NET.Test.Sdk 18.12.0`,
  `xunit 2.9.3` et `xunit.runner.visualstudio 4.0.2`, uniquement dans le projet
  de tests produit.

## Blocages et limites restant à lever

1. **Outillage Debug sans licence déclarée retiré.**
   [`AvaloniaUI.DiagnosticsSupport 2.2.3`](https://www.nuget.org/packages/AvaloniaUI.DiagnosticsSupport/2.2.3)
   figurait dans le graphe Desktop Debug initial ; son nuspec public n’indique
   ni expression de licence ni fichier de licence. La référence et
   `WithDeveloperTools()` ont été retirés : le graphe Debug reconstruit ne
   contient plus ce paquet, sans perte de fonctionnalité utilisateur.
   Ne pas redistribuer d’anciens binaires Debug qui l’incluent sans licence ou
   autorisation explicite. Référence publique complémentaire :
   [demande de clarification amont](https://github.com/AvaloniaUI/AvaloniaPro/issues/153).
2. **Notices tierces absentes des artefacts observés.**
   Le `publish` CLI inspecté contient son graphe d’exécution, mais pas de
   fichiers `LICENSE` ou `THIRD-PARTY-NOTICES`. Le Desktop copie la licence des
   polices, pas un inventaire général NuGet. Avant toute distribution, définir
   une notice tierce consolidée ou un mécanisme équivalent, y préserver les
   textes/avis requis et le vérifier dans chaque paquet outil, publication
   autonome et archive.
3. **Variantes non auditées comme livrables.**
   Aucun manifeste Release du Desktop ou du Serveur n’est présent. Le graphe
   Debug du serveur inclut EF Design et ses dépendances d’outillage, alors que
   `Microsoft.EntityFrameworkCore.Design` est marqué `PrivateAssets=all` ;
   la seule déclaration ne tranche pas ce qui doit figurer dans l’artefact
   final. Produire les artefacts exacts par configuration/RID, les comparer à
   leurs manifestes et réexaminer les licences avant de les distribuer.
4. **Provenance de la marque.**
   Confirmer l’auteur, la cession ou l’autorisation des trois SVG et du PNG,
   puis ajouter si nécessaire les notices et attributions correspondantes.
5. **Génération de projets.**
   L’inventaire des licences des projets générés n’est pas fourni ici. Il faut
   examiner séparément leurs verrous complets (NuGet/npm/Cargo/Python), les
   ressources ajoutées par les générateurs externes, et leurs éventuels
   composants natifs, pour chaque projet effectivement distribué.
6. **Images de conteneur et dépendances du système.**
   Cet inventaire ne couvre pas l’ensemble des paquets OS, bibliothèques
   natives ni notices des images de conteneur, runtimes et systèmes cibles.
   Il ne prétend donc pas être un audit complet des images OS ; cette
   vérification est distincte et reste à faire pour toute image ou plateforme
   effectivement redistribuée.
