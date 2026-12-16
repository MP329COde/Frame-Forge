# ADR 0001 : architecture modulaire .NET

- Statut : accepté.
- Date : 2026-12-08.

## Contexte

FrameForge doit exposer les mêmes règles métier dans une CLI, une application desktop, un serveur et un générateur de site, tout en restant utilisable hors ligne.

## Décision

Le domaine est isolé dans `FrameForge.Core`. Les interfaces utilisateur et les adaptateurs système sont séparés et réutilisent ce domaine. Les produits supplémentaires ne seront ajoutés que lorsqu'ils peuvent fournir un comportement réel et testable.

## Conséquences

Les règles de planification et de sécurité ne sont pas dupliquées entre interfaces. L'architecture peut s'étendre progressivement sans présenter des écrans ou services vides comme terminés.
