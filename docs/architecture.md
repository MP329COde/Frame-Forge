# Architecture cible

Le dépôt commence par un noyau .NET compilable et testable. Les projets métier
ne seront ajoutés qu'avec un comportement concret et des tests associés.

La cible du cahier des charges sépare :

- **Core** : domaine, validation des données et planification déterministe ;
- **Infrastructure** : processus contrôlés, fichiers, base locale et HTTP ;
- **Contracts** : formats et DTO partagés entre les produits ;
- **CLI** et **Desktop** : interfaces utilisant les mêmes contrats et le même
  moteur Core ;
- **Server** : API versionnée de catalogue, recettes et modèles, sans exécuter
  de recette ;
- **Site** : génération statique sans framework JavaScript lourd.

Ces projets cibles ne sont pas tous présents. Leur création est progressive et
ne doit pas être présentée comme une fonctionnalité livrée avant validation.
