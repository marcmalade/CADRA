# Catalogue local de LUTs pour CADRA

Dossier de travail : `C:\Users\lomba\ComfyUI\models\luts`.

- `mine` a servi de corpus de validation. Les 18 fichiers personnels ont été parsés et évalués sur 136 points RGB. Le contrôle d’interpolation utilise également une LUT identité connue.
- `others` contient 9 964 fichiers `.cube` indexés. Le rapport par fichier relève la taille des grilles, le domaine, l’empreinte, le titre, les mentions d’attribution présentes et les mesures de rendu.
- `cadra-selection` contient les 50 fichiers retenus et leurs empreintes vérifiées, `selection.json` et `index.jsonl`. Les 50 références couvrent huit familles et totalisent environ 37 Mo.

Le script `tools/index_luts.py` distingue les LUTs de conversion technique des candidats créatifs. Il compare les courbes et les couleurs sur une grille de sondes, donne plus de poids aux gris, vérifie la monotonie tonale et filtre les écrêtages les plus prononcés. La sélection retire les doublons binaires et privilégie les candidats éloignés des références déjà retenues, avec une limite par famille et par série de noms. La plus petite distance RMS pondérée observée entre les 50 signatures est de 0,07187 sur cette échelle de sondes. Cette mesure décrit la différence des transformations sur le corpus synthétique.

Les LUTs marquées Rec.709 ont une indication d’entrée dans leur nom ou leur titre. Les autres fichiers restent à qualifier sur des photographies et dans leur espace prévu. Les mentions d’origine restent dans le catalogue et les fichiers. L’application 0.1 et sa publication autonome ne contiennent aucun de ces fichiers.

Pour reproduire le catalogue depuis PowerShell avec Python et NumPy :

```powershell
python .\tools\index_luts.py 'C:\Users\lomba\ComfyUI\models\luts' 'C:\Users\lomba\ComfyUI\models\luts\cadra-selection'
```
