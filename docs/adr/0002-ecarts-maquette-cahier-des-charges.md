# ADR 0002 : écarts entre la maquette et le cahier des charges

- Statut : accepté.
- Date : 2026-12-09.

## Contexte

La maquette `FrameForge desktop-project/Main.dc.html` illustre les écrans et interactions souhaités, mais contient aussi des exemples fictifs et des choix qui contredisent les exigences de `instruction.txt`. Le cahier des charges est la référence pour les règles produit, la sécurité et les comportements réellement annoncés.

## Décisions

- Les projets générés utilisent `frameforge.json`, qui décrit la recette, sa version, les modules et les variables non secrètes. La variante `frameforge.yml` montrée dans la maquette n'est pas reprise.
- Aucune télémétrie n'est collectée. Le réglage de télémétrie de la maquette ne doit pas devenir une option produit.
- Le produit reste local-first : aucune instance « Cloud », aucun compte cloud obligatoire et aucun appel réseau non déclaré. Le partage distant éventuel passe par une instance auto-hébergée, lorsqu'il sera réellement implémenté.
- Les services visés par le cahier des charges sont PostgreSQL, Redis, un serveur mail de test et MinIO via Docker ou Podman. Les autres services de la maquette ne sont pas ajoutés sans décision produit et validation de leurs images, licences et versions.
- Les données de démonstration de la maquette — projets, compteurs, historique, états de services et résultats d'analyse — ne sont pas des données produit. Seules des données réelles issues des opérations disponibles peuvent être affichées.
- Une action n'est annoncée comme disponible que si elle est implémentée et vérifiable. Les écrans, boutons et retours simulés de la maquette ne constituent pas une fonctionnalité.

## Conséquences

Les écarts sont résolus en faveur de `instruction.txt`, même lorsque cela diffère de la maquette. Les fonctionnalités non encore implémentées restent signalées dans `docs/PLAN.md` et `docs/AVANCEMENT.md` ; elles ne sont ni maquillées par des valeurs fictives ni présentées comme terminées.
