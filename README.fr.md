# CADRA

CADRA est un atelier Windows de composition, de développement et d’impression photographique. CADRA 0.5.4 rend l’atelier de dessin accessible depuis la barre d’outils et permet de pivoter les planches paysage pour les imprimer sur du papier portrait.

## Lancer

Sous Windows 11 x64, exécuter [l’installateur de CADRA 0.5.4](https://github.com/marcmalade/CADRA/releases/download/v0.5.4/CADRA-0.5.4-Setup-win-x64.exe) pour le compte courant. Après compilation, ouvrir `publish/CADRA-0.5.4/CADRA.exe` en conservant les fichiers du dossier ensemble. Les deux distributions embarquent .NET et WPF.

Le bouton **?** en bas explique la commande survolée. `F1` ouvre le [manuel français](docs/MANUEL.fr.md). Le [manuel anglais](docs/MANUAL.en.md) est aussi accessible depuis le menu **Aide**.

1. Importer des photos, un dossier ou un projet `.cadra`.
2. Dans **Photos**, utiliser **↶ 90°** ou **↷ 90°** pour réorienter la sélection. Dans **Découpe…**, recadrer l’image, combiner des formes ou générer un motif, puis choisir **Ajouter en fin de bibliothèque**.
3. Double-cliquer sur une photo pour ouvrir **Ajuster**. Depuis la bibliothèque, la première retouche ajoute une nouvelle version. Ouvrir **Réglages avancés** pour accéder aux autres curseurs et **Plus…** pour les outils supplémentaires. Le séparateur de comparaison se déplace directement dans l’image.
4. Utiliser **Composer la sélection** pour placer les photos et créer les planches nécessaires, ou travailler dans **Composer** avec la bande de miniatures, les grilles, les modèles et les calques.
5. Double-cliquer sur une photo placée pour la retoucher dans sa zone. Le cadre masque le débordement. Les commandes de **Zone → Image dans le cadre** permettent de repositionner la photo ou de l’afficher en entier.
6. Ouvrir **Imprimer** ou `Ctrl+P`. Sélectionner le papier du pilote et vérifier la taille et les avertissements. Cliquer sur **Pivoter à 90° · papier portrait** pour tourner les pages paysage au tirage. Double-cliquer sur une photo pour la retoucher, puis revenir à l’impression.
7. Exporter un PDF ou des images depuis **Fichier → Exporter les planches…**. Enregistrer en `.cadra`. Les LUTs utilisées sont incorporées. Une copie portable incorpore aussi les octets des photos.

La bibliothèque de LUTs charge la sélection classée et le dossier personnel au premier accès. Le chemin se configure via `CADRA_LUT_ROOT`. **Format, marges et repères… → Lire les marges du pilote…** importe la zone imprimable déclarée dans le projet.

## Compiler et tester

Utiliser le SDK .NET 10 x64 ou le SDK local installé pendant le développement. Depuis la racine du dépôt dans PowerShell :

```powershell
.\build\build.ps1 -Publish
```

Le script restaure les paquets, compile la solution, exécute les tests et publie le dossier autonome avec ses licences et les manuels. Les tests génèrent leur corpus sous `artifacts/qa-draw-print`. Le test sur les 50 LUTs et les 18 personnelles utilise la bibliothèque locale lorsqu’elle est accessible.

Pour fabriquer l’installateur à partir de la sortie par défaut du script de publication, utiliser NSIS 3.13 depuis PowerShell 7 :

```powershell
.\build\build-installer.ps1 -MakeNsis 'C:\Outils\NSIS\makensis.exe' -PublishDirectory 'publish/CADRA-0.5.4'
```

[Composer avec les calques](docs/COMPOSITION.md) · [Découpes et motifs](docs/DECOUPES.md) · [Guide du développement](docs/DEVELOPPEMENT.md) · [Impression et export](docs/IMPRESSION.md) · [Effets et dessin](docs/CREATION.md) · [Catalogue des LUTs](docs/LUTS.md) · [Extensions](docs/EXTENSIONS.md) · [Architecture](ARCHITECTURE.md) · [Tests](TEST_REPORT.md) · [Limites connues](KNOWN_LIMITATIONS.md) · [Licences](docs/LICENCES.md)
