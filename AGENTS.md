# Instructions pour les agents

- Répondre et rédiger l'interface et la documentation en français ; utiliser
  l'anglais pour le code et les identifiants.
- Lire `.github/copilot-instructions.md` et `docs/AVANCEMENT.md` avant de
  reprendre le travail.
- Ne présenter comme opérationnelle aucune fonctionnalité absente. Mettre à
  jour `docs/AVANCEMENT.md` après chaque étape validée.
- Utiliser le SDK exact défini dans `global.json` et les versions centralisées
  dans `Directory.Packages.props`.
- Avant toute modification : inspecter les tests et les conventions existantes.
  Après modification, exécuter au minimum les commandes ciblées documentées
  dans le README.
- Ne jamais introduire de secret, télémétrie, commande shell assemblée depuis
  une entrée utilisateur, ou action externe non explicitement demandée.
- Ne pas publier de paquet, binaire ou déploiement, et ne pas fusionner une
  Pull Request.
