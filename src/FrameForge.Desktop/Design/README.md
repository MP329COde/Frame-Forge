# Ressources de design

`design/tokens.json` est embarqué lors de la compilation. `TokenResources` crée les
ressources Avalonia au chargement de l'application ; aucune étape ni dépendance
externe n'est nécessaire. Une valeur ou une référence de couleur invalide fait
échouer le chargement plutôt que de conserver une ancienne valeur.

Les clés générées utilisent `Token`, la catégorie et le nom du token en PascalCase,
par exemple `TokenColorBg`, `TokenSpacingSpace1` et `TokenSizeSidebarWidth`.
Les couleurs et ombres sont disponibles pour les variantes Dark, Light et
HighContrast. Les clés historiques des vues restent des alias des tokens, y
compris les espacements et bordures composés. Les ressources propres à
l'application et les géométries restent dans `FrameForgeTheme.axaml`.

Il n'y a plus de dégradé décoratif (DSGN-DA-03). Les ressources d'accent du thème
Fluent (cases, interrupteurs, radios, sélection) sont redirigées vers la braise de
la marque dans `TokenResources` ; le contour d'un contrôle vient de `border-strong`.

Les noms de familles sont repris des tokens ; les polices (IBM Plex Sans, JetBrains Mono) sont
embarquées comme ressources Avalonia depuis `design/fonts/` (voir `docs/FONTS.md`).
