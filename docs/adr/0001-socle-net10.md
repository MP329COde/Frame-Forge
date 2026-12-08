# ADR 0001 : socle .NET 10 et progression par étapes

- **Statut :** accepté
- **Date :** 2026-12-08

## Contexte

Le dépôt ne contenait que son titre. Le cahier des charges demande une solution
multi-projets ambitieuse et impose .NET 10, mais chaque étape doit rester
compilable et ne pas annoncer des fonctions simulées.

## Décision

Verrouiller le SDK sur .NET 10.0.404, centraliser les options et versions NuGet,
et établir d'abord une solution Core avec un test. Ajouter les autres projets
au fur et à mesure que leurs fonctions réelles sont implémentées.

## Conséquences

Le dépôt fournit une base reproductible pour le développement, pas encore les
produits finaux. La version SDK verrouillée devra être mise à jour explicitement
si elle n'est pas disponible chez un contributeur ou runner.
