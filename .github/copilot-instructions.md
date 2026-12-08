# Instructions Copilot

Le dépôt est au début de son développement. Lire `AGENTS.md` et
`docs/AVANCEMENT.md` avant toute tâche. Respecter l'étape inachevée la plus
ancienne du plan plutôt que de créer des écrans ou commandes fictifs.

Les documents et interfaces destinés aux utilisateurs sont en français ; le
code, les noms techniques et les identifiants sont en anglais. La version de
SDK est verrouillée par `global.json`. Les dépendances NuGet sont centralisées.

Commandes de validation depuis la racine :

```bash
dotnet restore FrameForge.sln
dotnet build FrameForge.sln --configuration Release --no-restore
dotnet test FrameForge.sln --configuration Release --no-build
dotnet format FrameForge.sln --verify-no-changes
```

Décrire honnêtement les fonctionnalités, les commandes exécutées, les systèmes
testés et les limitations dans `docs/AVANCEMENT.md`. Ne pas publier, déployer ou
fusionner sans demande explicite.
