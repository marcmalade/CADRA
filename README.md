# CADRA

CADRA est un atelier Windows de composition, de développement et d’impression photographique. La version 0.3 ajoute l’aperçu d’impression, les exports multipages et un atelier de dessin sur la photo.

## Lancer

Ouvrir `publish/phase3-win-x64/CADRA.exe` sous Windows 11 x64. Conserver les fichiers du dossier ensemble. La publication autonome embarque .NET et WPF.

1. Importer des photos, un dossier ou un projet `.cadra`.
2. Dans **Composer**, choisir **Grille…** ou **Modèles…**. Cliquer **Paginer** ou placer les photos depuis la bande de miniatures.
3. Double-cliquer sur une photo pour ouvrir **Ajuster**. Choisir la portée **Cette occurrence** pour développer uniquement le placement sélectionné, ou **Source partagée** pour partager les réglages de la photo.
4. Modifier les réglages, lancer **AUTO NATURAL**, ajouter une LUT ou une simulation argentique. Glisser la poignée **Séparateur** sur la photo et choisir **Inverser les côtés** au besoin. Les commandes **Effets…** et **Dessin…** s’appliquent à la portée de développement choisie.
5. Ouvrir **Imprimer** ou `Ctrl+P`. Sélectionner le papier du pilote et vérifier la taille et les avertissements. Double-cliquer sur une photo pour la retoucher, puis revenir à l’impression.
6. Exporter un PDF ou des images depuis **Fichier → Exporter les planches…**. Enregistrer en `.cadra`. Les LUTs utilisées sont incorporées. Une copie portable incorpore aussi les octets des photos.

La bibliothèque de LUTs charge la sélection classée et le dossier personnel au premier accès. Le chemin se configure via `CADRA_LUT_ROOT`. **Format, marges et repères… → Lire les marges du pilote…** importe la zone imprimable déclarée dans le projet.

## Compiler et tester

Utiliser le SDK .NET 10 x64 ou le SDK local installé pendant le développement. Depuis la racine du dépôt dans PowerShell :

```powershell
.\build\build.ps1 -Publish
```

Le script restaure les paquets, compile la solution, exécute les tests et publie le dossier autonome avec ses licences. Les tests génèrent leur corpus sous `artifacts/qa-phase3`. Le test sur les 50 LUTs et les 18 personnelles utilise la bibliothèque locale lorsqu’elle est accessible.

[Guide du développement](docs/DEVELOPPEMENT.md) · [Impression et export](docs/IMPRESSION.md) · [Effets et dessin](docs/CREATION.md) · [Catalogue des LUTs](docs/LUTS.md) · [Extensions](docs/EXTENSIONS.md) · [Architecture](ARCHITECTURE.md) · [Tests](TEST_REPORT.md) · [Limites connues](KNOWN_LIMITATIONS.md) · [Licences](docs/LICENCES.md)
