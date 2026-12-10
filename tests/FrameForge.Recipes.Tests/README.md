# Validation des recettes

Ce projet indépendant exerce les six recettes embarquées via le planificateur et le générateur réels. Par défaut, les six tests sont ignorés : ils téléchargent des dépendances et exécutent leurs outils. Pour les autoriser explicitement :

```sh
FRAMEFORGE_RECIPES_FULL=1 FRAMEFORGE_RECIPES_PYTHON=python3.12 dotnet test tests/FrameForge.Recipes.Tests/FrameForge.Recipes.Tests.csproj --logger "console;verbosity=detailed"
```

Le workflow CI propose la même validation native sur Windows, macOS et Linux uniquement via déclenchement manuel avec `full_recipe_validation=true`. Python 3.12 et Rust 1.97.1 sont sélectionnés ; les bibliothèques Tauri Linux sont installées sur le runner éphémère. Cette matrice est configurée mais n’a pas été exécutée à distance : aucun push ni déclenchement n’a été effectué. Une théorie ignorée représente les six recettes non exécutées dans le compteur xUnit par défaut.

Il faut .NET 10, Git, Node/npm, Python 3.10–3.13 avec venv/pip, Rust/Cargo et les prérequis natifs Tauri. Une absence ou une compilation en échec fait échouer le test, jamais réussir silencieusement. Avalonia.Templates 12.2.1 est installé uniquement dans le profil .NET privé du test. Profils, caches et fichiers temporaires sont isolés sous le dossier de sortie `bin/…/.validation`, puis supprimés : ils ne deviennent pas des sources du projet lors d’une compilation concurrente. La réutilisation des serveurs de compilation est désactivée pour ces projets isolés. Les téléchargements nécessitent l’accès réseau ; le chemin Python est configurable par `FRAMEFORGE_RECIPES_PYTHON`. Les dépendances Tauri utilisent `--locked` et la télémétrie Next.js est désactivée.

La suite vérifie l'inventaire et le manifeste, compile chaque projet puis exerce une réponse HTTP ASP.NET Core et Next.js, le rendu React, une requête ASGI FastAPI, les types Avalonia et les tests Rust Tauri. Elle ne lance pas d'interface graphique et ne valide pas les plateformes non exécutées. Sous Windows, le lanceur npm réutilise le résolveur existant pour trouver `node.exe` et `npm-cli.js` depuis le PATH, puis transmet les arguments séparément, sans shell. Deux tests locaux vérifient ce vecteur et le refus d'un CLI absent ; l'exécution native Windows reste non vérifiée.
