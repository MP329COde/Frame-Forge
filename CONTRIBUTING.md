# Contribuer

Les contributions sont les bienvenues. Avant de commencer, lisez
[`AGENTS.md`](AGENTS.md) et [`docs/AVANCEMENT.md`](docs/AVANCEMENT.md).

## Prérequis et validation

Installez le SDK .NET 10.0.404, puis exécutez depuis la racine :

```bash
dotnet restore FrameForge.sln
dotnet build FrameForge.sln --configuration Release --no-restore
dotnet test FrameForge.sln --configuration Release --no-build
dotnet format FrameForge.sln --verify-no-changes
```

Les textes destinés aux utilisateurs sont en français ; le code et les
identifiants sont en anglais. Toute fonctionnalité nouvelle doit être réelle,
testée et reflétée dans `docs/AVANCEMENT.md`. N'ajoutez pas de dépendance sans
justification et vérifiez sa licence et son état de sécurité.
