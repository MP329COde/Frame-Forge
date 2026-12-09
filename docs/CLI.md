# Codes de sortie de la CLI

Les commandes `frameforge` utilisent les codes suivants :

| Code | Signification |
| ---: | --- |
| `0` | La commande s'est terminée avec succès. |
| `1` | Erreur d'exécution ou de lecture (catalogue, diagnostic ou stockage), ou syntaxe/commande CLI invalide. |
| `2` | Entrée invalide, option incompatible, modèle indisponible ou plan bloqué. |
| `3` | L'utilisateur a refusé la confirmation interactive de génération. |
| `130` | L'exécution a été interrompue par Ctrl+C ; le processus actif est annulé lorsque la commande le permet. |

`project run <script>` renvoie le code de sortie du processus lancé. Il peut donc retourner un autre code que ceux de FrameForge.

## Sorties JSON

Les commandes de lecture acceptent `--json` : `catalog list|search|show`, `catalog modules list|show`, `describe`, `doctor`, `template list`, `project list` et `config get`. Les aperçus de commandes de création ou d'exécution (`new --dry-run` et `project run --dry-run`) restent des plans lisibles par un humain et ne lancent aucun processus.

## Complétion et interactions

`completion bash|zsh|fish` écrit le script de complétion correspondant sur la sortie standard ; la commande ne l'installe pas. La CLI respecte `NO_COLOR` pour désactiver les couleurs.

`new --non-interactive` interdit toute demande de confirmation. Après l'affichage du plan, la génération exige aussi `--yes` ; sans cette option, la commande s'arrête avec le code `2`.
