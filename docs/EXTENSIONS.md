# Extensions locales de CADRA 0.2

Le gestionnaire découvre les manifestes `*.cadra-plugin.json` d’un dossier choisi ou installe un manifeste individuel. L’extension reste désactivée jusqu’à activation explicite. Le gestionnaire affiche la description, la version, la licence, le chemin et la dernière erreur. L’empreinte SHA-256 du binaire est vérifiée avant exécution.

## Filtre .NET API v1

Référencer `CADRA.Core` 0.2 et implémenter `Cadra.Core.ICadraFilterV1`. La classe publique doit avoir un constructeur sans argument. Le worker fournit une image en RVB sRGB linéaire avec alpha droit, quatre nombres float par pixel, lignes de haut en bas. Le filtre écrit dans le tampon et garde la largeur et la hauteur. Les valeurs non finies sont rejetées. La signature possède un dictionnaire de paramètres numériques pour l’évolution de l’API, vide dans cette version.

Exemple de manifeste voisin de l’assembly :

```json
{
  "id": "atelier.correction",
  "name": "Correction atelier",
  "version": "1.0",
  "apiVersion": 1,
  "license": "Licence de l’auteur",
  "description": "Filtre sur une copie de travail.",
  "binary": "Correction.dll",
  "type": "Atelier.Correction"
}
```

CADRA lance son exécutable en mode worker. Le filtre reçoit une copie PNG développée dans un dossier de travail. L’hôte réimporte un résultat aux dimensions vérifiées comme version séparée. Le processus expire après 45 s. Le plugin s’exécute avec les permissions Windows du compte. L’isolation protège le processus de composition d’un plantage du filtre.

## Adaptateurs

- **G’MIC CLI** utilise un exécutable fourni et activé par l’utilisateur. Il lance une commande de netteté légère sur une copie. Aucun binaire G’MIC n’est fourni. Le test avec un exécutable G’MIC installé reste à faire. [Référence G’MIC](https://www.gmic.eu/tutorial/command_guide.html)
- **OpenFX** nécessiterait un hôte natif, notamment les suites de propriétés, paramètres, clips, buffers et les actions de rendu. Le processus de travail peut héberger un futur adaptateur. La version actuelle prend en charge le protocole .NET CADRA v1 pour les filtres image. [Spécification Image Effect](https://openfx.readthedocs.io/en/latest/Reference/ofxImageEffectAPI.html)
- **XMP** traduit un sous-ensemble explicite des champs numériques Camera Raw. Le rapport d’import montre les champs traduits et ignorés. L’application propose des réglages équivalents dans son moteur.
- **Éditeur externe** ouvre une copie PNG dans un programme choisi. La réimportation crée une photo supplémentaire, avec sa propre référence. Les originaux de la bibliothèque restent intacts.
