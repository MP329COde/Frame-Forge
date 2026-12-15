# Questions fréquentes

## Pourquoi cette confirmation ?

FrameForge demande une confirmation avant tout ce qui modifie quelque chose : écrire un projet, appliquer une correction, mettre à jour un manifeste, démarrer ou arrêter un conteneur, supprimer un modèle. La confirmation affiche ce qui va se passer (programme et arguments, fichiers, réseau) pour que vous décidiez en connaissance de cause. Ce réglage ne peut pas être désactivé dans les Paramètres. En ligne de commande, `--yes` confirme à votre place ; `--dry-run` montre le plan sans rien faire.

## Qu’est-ce qui est envoyé sur le réseau ?

Par défaut, rien. FrameForge ne contient aucune télémétrie. Une opération n’accède à Internet que si vous la déclenchez et la consentez explicitement ; la liste exacte est dans la [confidentialité](CONFIDENTIALITE.md).

## Pourquoi mon projet n’est-il pas généré alors que le plan s’affiche ?

Un plan peut être bloqué : outil requis absent, destination déjà existante, variable obligatoire non renseignée, module incompatible. Le plan indique la cause. Corrigez-la, ou ouvrez le [dépannage](DEPANNAGE.md).

## Pourquoi FrameForge refuse-t-il mon dossier de destination ?

Parce qu’il existe déjà. FrameForge n’écrase jamais un fichier ou un dossier : choisissez un autre nom ou un autre dossier parent.

## Pourquoi les dépendances ne sont-elles pas installées ?

Les installer télécharge du code depuis Internet et peut exécuter des scripts. FrameForge laisse cette étape explicite : lancez vous-même `dotnet restore` ou `npm install`, ou donnez le consentement réseau prévu pour React. Le README du projet généré décrit la suite.

## La description est-elle analysée par une IA ?

Non. C’est une analyse locale par mots-clés, déterministe. Rien n’est envoyé.

## Quelle différence entre recette, module et modèle ?

Une recette décrit comment créer un projet ; un module est un ajout facultatif à une recette ; un modèle est une sélection que vous avez enregistrée. Voir le [glossaire](GLOSSAIRE.md).

## Pourquoi seuls six frameworks sont-ils générables ?

Le catalogue compte 65 fiches informatives, mais une fiche n’est générable que si une recette validée existe : ASP.NET Core, Avalonia, React, FastAPI, Next.js et Tauri. Elles sont toutes au niveau « expérimental ». Vous pouvez ajouter vos recettes dans Nouveau framework.

## Un test ou une fonction annoncée ne marche pas sur mon système. Est-ce normal ?

Possible : les validations ont surtout été faites sous macOS, et le rendu graphique est testé en mode sans écran. L’[avancement](AVANCEMENT.md) liste ce qui est réellement vérifié et les limites.

## Où sont enregistrées mes données ?

Dans le dossier de données locales de votre profil utilisateur : préférences (JSON), historique des projets (SQLite), modèles, journal d’activité. Rien n’est partagé. L’export de configuration n’inclut ni l’historique ni les secrets.

## Comment retirer un projet de la liste ?

Dans Projets ou avec `frameforge project remove <dossier>`. Seule l’entrée de la liste disparaît ; le dossier reste sur le disque.

## Puis-je utiliser FrameForge sans Internet ?

Oui. Le catalogue, la documentation, la description, le diagnostic et la génération hors ligne (FastAPI, Next.js, Tauri, et les projets .NET sans restauration) fonctionnent sans réseau.

## L’interface existe-t-elle dans d’autres langues ?

Non : seule l’interface française est disponible actuellement.
