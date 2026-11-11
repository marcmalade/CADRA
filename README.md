# CADRA

CADRA est un atelier Windows de composition de planches photographiques. La version 0.1 couvre les documents, l’importation, la mise en page et la pagination.

## Lancer

Ouvrir `publish/win-x64/CADRA.exe` sous Windows 11 x64. Conserver les fichiers du dossier ensemble. L’application publiée embarque les runtimes .NET et WPF. Elle fonctionne en local.

1. Importer des photos ou un dossier dans **Photos**. Le glisser-déposer depuis l’Explorateur et le collage d’images sont disponibles.
2. Dans **Composer**, choisir **Grille…** ou **Modèles…**. Cliquer **Paginer** ou placer les photos depuis la bande de miniatures.
3. Cliquer sur une zone pour choisir son format, son masque ou son cadrage. Ctrl+clic sélectionne plusieurs zones. Alt+glisser déplace le cadrage et Maj+glisser échange deux photos.
4. Enregistrer en `.cadra`. Une copie portable incorpore les octets des sources. Le menu **Fichier** permet aussi de relocaliser les sources liées.
5. Utiliser **Aperçu** pour voir le rendu propre. Pour afficher la zone réelle du pilote, ouvrir **Format, marges et repères… → Lire les marges du pilote…** et choisir l’imprimante.

Les commandes **Exporter la page en PNG** et **Imprimer la page** utilisent le moteur de composition. L’impression de la page active demande un format et une orientation compatibles dans le dialogue Windows, puis confirme l’envoi à taille réelle.

## Compiler et tester

Installer le SDK .NET 10 x64 ou utiliser le SDK local installé pendant cette livraison. Depuis la racine du projet dans PowerShell :

```powershell
.\build\build.ps1 -Publish
```

Le script restaure les paquets officiels, compile la solution, exécute les tests et publie la version autonome avec ses licences. Les tests fabriquent leurs images dans `artifacts/qa`. La solution est `CADRA.slnx`.

Les détails de l’architecture et du format sont dans [ARCHITECTURE.md](ARCHITECTURE.md). Voir aussi [TEST_REPORT.md](TEST_REPORT.md), [KNOWN_LIMITATIONS.md](KNOWN_LIMITATIONS.md) et [docs/LICENCES.md](docs/LICENCES.md).
