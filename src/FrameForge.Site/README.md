# Jetons du site

Le générateur embarque `design/tokens.json` à la compilation et produit les
variables dans `assets/site.css`, sans accès réseau. Les noms des jetons
deviennent des propriétés CSS de même nom (par exemple `--surface-raised`) ;
les références entre jetons deviennent des `var(...)`. Les familles
typographiques utilisent `--font-family-*` et les styles
`--type-<nom>-<propriété>` (par exemple `--type-body-font-size`).

Le thème sombre est la valeur par défaut. La préférence système claire
sélectionne les valeurs claires ; la préférence de contraste élevé sélectionne
les valeurs de contraste, y compris si le système demande aussi le thème clair.
Les autres valeurs du site qui ne proviennent pas de jetons restent distinctes.

Les familles CSS sont issues des jetons, mais les fichiers de polices indiqués
par ceux-ci ne sont pas fournis au site : le navigateur utilise les polices
locales ou les familles de repli. Les champs descriptifs et exemples des
jetons ne sont pas des valeurs CSS.
