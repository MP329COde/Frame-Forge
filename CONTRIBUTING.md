# Contribuer à FrameForge

Les contributions sont les bienvenues. Avant de modifier le code, consultez `AGENTS.md` et `docs/AVANCEMENT.md`.

## Développement local

Installez le SDK .NET 10.0.404, puis exécutez :

```sh
dotnet restore FrameForge.sln
dotnet build FrameForge.sln --no-restore
dotnet test FrameForge.sln --no-build
dotnet format FrameForge.sln --verify-no-changes
```

Les changements doivent être ciblés, testés et documentés. N'ajoutez pas de fonctionnalité d'interface sans comportement réel. Les recettes ne doivent jamais exécuter de scripts arbitraires.

## Pull requests

Décrivez le comportement modifié, les tests exécutés et les limitations connues. Ne déclarez pas les plateformes non testées comme validées.
