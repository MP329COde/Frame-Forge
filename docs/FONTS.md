# Polices embarquées

L’application Desktop utilise Inter pour l’interface et JetBrains Mono pour le code, sans téléchargement au lancement ni dépendance aux polices installées sur le système.

- **Inter** est embarquée par le paquet `Avalonia.Fonts.Inter`, dont la version est centralisée dans `Directory.Packages.props`. Le Desktop référence explicitement la collection de ressources du paquet, enregistrée par `WithInterFont()`.
- **JetBrains Mono Regular** est le fichier TrueType original, non modifié, sous `design/fonts/JetBrainsMono-Regular.ttf`. Source : [révision `19371302b95d218af43299bce79ddbddd0bc364d`](https://github.com/JetBrains/JetBrainsMono/blob/19371302b95d218af43299bce79ddbddd0bc364d/fonts/ttf/JetBrainsMono-Regular.ttf). Empreinte SHA-256 : `e6fd0d7e91550b3ed2b735d4312474362c4716edc4fc0577a0f61ed782d5aed1`.

Les deux polices sont sous **SIL Open Font License 1.1**. Leurs notices et le texte de la licence sont conservés dans [`design/fonts/OFL.txt`](../design/fonts/OFL.txt), copié dans `Licenses/Fonts-OFL.txt` à côté de l’exécutable Desktop. Références originales : [Inter](https://github.com/rsms/inter/blob/353b61b9f4430d5f420d56605a6e7993e0941470/LICENSE.txt) et [JetBrains Mono](https://github.com/JetBrains/JetBrainsMono/blob/19371302b95d218af43299bce79ddbddd0bc364d/OFL.txt).

Ces polices peuvent être intégrées au logiciel conformément à cette licence ; elles ne sont pas vendues séparément et aucun nom de police modifiée n’est créé. Les autres dépendances restent soumises à leurs propres licences : ce document ne constitue pas un audit complet des dépendances du dépôt.
