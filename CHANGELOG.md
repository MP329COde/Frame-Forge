# Journal des modifications

Les modifications notables seront consignées ici. Le projet n'a pas encore publié de version.

- DEP-04 : analyse locale Cargo en lecture seule (sans intégration CLI ou interface).
  Inventaire des dépendances normales, de développement, de compilation et par cible ;
  association par nom aux seules entrées crates.io uniques du `Cargo.lock` voisin.
  Les alias sont conservés ; les dépendances transitives ne sont pas ajoutées.
  Les sources alternatives et dépendances héritées sont signalées non prises en charge ;
  les workspaces et remplacements de sources sont refusés sans sélectionner de membre.
  Lectures bornées, TOML invalide et liens symboliques refusés. Aucun outil Rust,
  script ou accès réseau ; aucune vérification de fraîcheur ou de sécurité.
  Limites : manifeste de 1 Mio, verrou de 8 Mio, profondeur TOML de 64,
  10 000 éléments par document ; les cibles, fonctionnalités et plages de versions
  ne sont pas évaluées et les verrous parents ne sont jamais utilisés.
