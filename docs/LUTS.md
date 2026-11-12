# Catalogue local de LUTs

Dossier local : `C:\Users\lomba\ComfyUI\models\luts`. CADRA utilise `CADRA_LUT_ROOT` si la variable indique une autre racine.

| Collection | Contenu |
| --- | --- |
| `cadra-selection/Camera` | 1 LUT liée à un profil caméra |
| `cadra-selection/Artistic` | 12 LUTs créatives et cinéma |
| `cadra-selection/Filter` | 18 LUTs de filtre et de correction stylistique |
| `cadra-selection/Monochrome` | 5 LUTs noir et blanc |
| `cadra-selection/Film` | 8 LUTs à caractère argentique |
| `cadra-selection/Portrait` | 6 LUTs pour portrait et peau |
| `mine` | 18 LUTs personnelles dans **Mes LUTs** |
| `others` | Bibliothèque d’origine, 9 964 fichiers indexés |

Le classement contient 50 références. `selection.json` décrit les chemins relatifs, familles, domaines, tailles, métadonnées et empreintes. `index.jsonl` conserve l’index initial. CADRA lit le manifeste et `mine`, puis valide et déduplique les LUTs par SHA-256. Les 50 références et les 18 personnelles ont été testées dans le moteur CADRA.

En phase 3, `GSG_LUT_Specialty_InstantPhoto.cube` a rejoint **Film** à la place de `Halloween Film LUT #47.cube`, dont l’original reste dans `others`. L’index indique 55 variantes Canon C-Log et une référence InstantPhoto. La recherche par nom n’a trouvé aucune émulation identifiée Rollei, Leica ou Polaroid dans l’index. **Argentique** propose désormais des recettes originales instantanées crème et bleu-vert, bi-objectif et télémétrique noir et blanc. Une LUT Canon C-Log attend un signal Canon Log adapté.

Le gestionnaire accepte les fichiers CUBE 1D et 3D, les 3DL à ordre bleu rapide et les HaldCLUT PNG/TIFF validés. Il gère l’import multi-fichier, dossier ou ZIP, la surveillance pendant l’ouverture de la bibliothèque, les aperçus sur la photo active, la recherche, les tags, le tri, les favoris et l’intensité par défaut. Les LUTs agissent sur les valeurs sRGB encodées dans leur domaine déclaré. Les tables conçues pour un Log caméra demandent un signal préparé pour ce Log.

Le script `tools/index_luts.py` a produit la première sélection par mesure de 136 sondes RGB, déduplication et diversité inter-signatures. Pour recalculer ce classement initial, utiliser un répertoire de sortie différent. La publication autonome ne contient aucune LUT de ces collections.
