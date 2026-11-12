# Rapport de vérification · CADRA

## 11 novembre 2026 · Phase 1

### Build et suite automatisée

Windows x64, SDK .NET 10.0.404 et runtime Desktop 10.0.15. La compilation Release de `CADRA.slnx` produit zéro avertissement et zéro erreur. La suite de non-régression passe **13 scénarios sur 13**.

| Contrôle | Résultat |
| --- | --- |
| Import | 100 fichiers JPEG, PNG, TIFF 8 et 16 bits, BMP et WebP réellement décodés. Transformation EXIF vérifiée sur un échantillon. |
| Géométrie | A4 en millimètres. Cellules 4×4 de 45,25 × 67 mm à marges de 10 mm et gouttières de 3 mm. Grilles exactes, rotation d’optimisation, formats plus petits et quatre modes de dimension uniforme vérifiés. |
| Pagination | 37 images → 16 + 16 + 5. 100 images → 16 + 16 + 16 + 16 + 16 + 16 + 4. Ordre, modes, conservation des occurrences et verrous vérifiés. |
| Édition | Dépôt multiple et remplacement avec conservation du cadrage. Subdivision récursive, reflow A5, déplacement précis, rejet du chevauchement, historique et masques SVG simples. |
| Modèles | 43 géométries intégrées validées. Cadre diapositive 50 × 50 mm avec fenêtre 36 × 24 mm et format identité 35 × 45 mm contrôlés. Réouverture d’un modèle de subdivision JSON. |
| Stockage | Enregistrement et réouverture du projet lié et portable. Réouverture portable avec source déplacée, contrôle des SHA-256, archive altérée rejetée et sauvegarde interrompue sans changement du projet en place. |
| Rendu | A4 PNG à 300 DPI, 2 480 × 3 508 pixels. Contenu photo présent et DPI enregistré. |

Reproduire avec `./build/build.ps1 -Publish`. Les résultats locaux et les fichiers de démonstration se trouvent sous `artifacts/qa`.

### Vérification de la fenêtre Windows

L’exécutable autonome a été lancé. Le parcours a importé 100 images depuis le sélecteur de dossier, généré une grille 4×4 et ses sept pages, déplacé une miniature sur une photo existante, annulé puis rétabli le remplacement, subdivisé un cadre et enregistré la géométrie comme modèle personnel. La planche a été inspectée à l’écran.

Le processus de test a été arrêté après validation du point de récupération. Au redémarrage, CADRA a récupéré les 100 références, les sept pages et la subdivision, avec 17 zones sur la première feuille et 16 occurrences présentes. Dans le build final, la zone ajoutée a reçu la photo restante. Le fichier a été enregistré puis rouvert depuis Ouvrir récent. La zone, son placement et les 100 sources ont été retrouvés. Le corpus est synthétique.

### Imprimante A4

Le pilote Windows a déclaré deux files HP DeskJet 3700 en A4 portrait. Les surfaces mesurées sont de 204,07 × 281,33 mm et 204,08 × 281,34 mm. Marges d’environ 2,96 mm à gauche, en haut et à droite, et 12,7 mm en bas. Vérification en lecture seule des capacités Windows.

### Catalogue LUT local

9 964 LUTs de `others` et 18 LUTs de `mine` analysées. Le classement retient 50 fichiers et leurs empreintes SHA-256 sont vérifiées. La qualification est numérique, sur des sondes RGB. Voir [docs/LUTS.md](docs/LUTS.md).

## 12 novembre 2026 · Phase 2

Compilation Release et publication autonome Windows x64 vérifiées avec le SDK .NET 10.0.404. Zéro avertissement, zéro erreur et **26 scénarios réussis sur 26**, dont 13 consacrés au développement.

| Contrôle | Résultat |
| --- | --- |
| Développement | Gris neutres, dégradé monotone, exposition linéaire, précision TIFF 16 bits, balance des blancs et protection des hautes lumières vérifiés. |
| AUTO | Cinq modes, intensité, ombres et reprise manuelle testés. Contrôle visuel sur quatre images de référence. Sur le portrait, après ajustement du garde-fou, les blancs écrêtés passent de 0 % à 0,35 % et la luminance médiane passe de 0,247 à 0,278. |
| LUTs | CUBE 1D et 3D, domaines, ordre des axes, 3DL, HaldCLUT et ZIP testés. Les 50 LUTs classées et les 18 LUTs personnelles ont été chargées. Les empreintes des 50 fichiers classés correspondent à l’index. |
| Couleur | Épreuve ICC RVB vérifiée avec WIC. Une source Display P3 à profil incorporé convertit le pixel de test en sRGB 204/99/66, comme la conversion de référence. |
| Composition et stockage | Rendu sans déformation vérifié, avec perspective et recadrage. Lecture d’une archive v1 et réouverture d’une archive v2 avec réglages, variante et LUT incorporée. |
| Extensions | Un filtre .NET de test exécuté en processus séparé a produit l’image attendue. G’MIC CLI exige une installation externe pour le test d’intégration. |

Dans la fenêtre Windows, le double-clic depuis la planche et son aperçu ouvre Ajuster. Le parcours a appliqué AUTO NATURAL, une LUT à 37 % et la simulation Négatif portrait fin. Les réglages ont été collés sur deux photos, avec annulation et rétablissement vérifiés sur un collage. Le retour à la composition, l’enregistrement et la réouverture d’une planche de 100 placements sur sept pages ont conservé le développement. Les comparaisons côte à côte et avec séparateur ont été contrôlées, y compris l’alignement du séparateur sur une photo verticale centrée.

Reproduire avec la commande de publication ci-dessus. Le journal de build et le projet de démonstration se trouvent sous « artifacts/qa-phase2 ».
