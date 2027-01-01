# Manuel de CADRA

## Prise en main

CADRA réunit la composition de planches photo, le développement des images et la préparation du tirage. Les corrections, les masques et le dessin s’enregistrent comme des réglages du projet. Tu peux réutiliser la même image dans plusieurs cadres avec des réglages différents.

1. Décompresse le dossier portable et lance `CADRA.exe`. Garde l’exécutable et les fichiers qui l’accompagnent ensemble.
2. Dans **Photos**, importe tes images. Sélectionne une photo et ouvre **Découpe…** si tu veux un cadrage ou un masque. Utilise **Composer la sélection** pour remplir la planche ou **Ajouter en calques** pour un assemblage libre.
3. Dans **Ajuster**, développe une photo ou tourne-la avec **↶ 90°** et **↷ 90°**. Dans **Composer**, clique sur une forme pour régler son placement dans **Zone**.
4. Ouvre **Imprimer** pour vérifier le papier, l’échelle et les marges, ou **Fichier → Exporter les planches…** pour créer des fichiers. Enregistre le projet avec `Ctrl+S` pour le rouvrir plus tard.

## Écran, navigation et aide

- Les onglets suivent le flux **Photos → Ajuster → Composer → Imprimer**. **Composer** montre la feuille, la bande de photos et l’inspecteur. La molette zoome. Le glissement avec le bouton du milieu déplace la vue. **Ajuster** sous la feuille réinitialise le cadrage de la vue. **Aperçu** masque les guides d’édition. **Toutes les pages** affiche les miniatures.
- **Photos** montre la bibliothèque et ses filtres. **Ajuster** ouvre le laboratoire et son aperçu de l’image entière. **Imprimer** simule le papier et prépare l’envoi au pilote.
- Le volet de droite contient **Page** pour la géométrie de la feuille, **Zone** pour les placements, **Photo** pour la bibliothèque et **Développer** pour les corrections. Redimensionne le volet et la bande en glissant leur séparateur. **Affichage → Espaces de travail…** enregistre et rappelle une configuration.
- Le bouton **?** en bas active l’aide contextuelle. Pointe une commande, une option ou un menu pour lire son rôle dans la barre du bas. Le menu **Aide** contient les deux manuels, le démarrage, les raccourcis et le diagnostic. `F1` ouvre le manuel. Dans le manuel, change de langue, sélectionne un chapitre ou saisis un terme dans la recherche.

## Projets, import et bibliothèque

- **Fichier → Importer photos…** (`Ctrl+I`) accepte plusieurs fichiers. Importe un dossier pour rechercher aussi dans ses sous-dossiers. Tu peux glisser les fichiers sur CADRA. JPEG, PNG, TIFF, BMP et WebP sont pris en charge. HEIF et RAW dépendent des codecs Windows installés.
- La bibliothèque filtre par nom, appareil ou objectif, type original ou découpe, et favoris. Trie par ordre du projet, nom, date, dimensions ou statut non placé. `Ctrl+clic` et `Maj+clic` sélectionnent plusieurs vignettes. Le menu Photos permet de changer le nom et le nombre de répétitions, de marquer un favori, de dupliquer, de tourner à 90° et de déplacer les photos dans l’ordre du projet.
- **Enregistrer** conserve un projet `.cadra` lié aux photos d’origine, sauf pour les ressources déjà incorporées. **Enregistrer une copie portable…** incorpore les photos et les LUTs utilisées. Prends cette copie pour ouvrir le projet sur un autre PC. **Enregistrer une copie…** laisse le document courant ouvert à son emplacement actuel.
- En cas de déplacement d’un fichier, utilise **Fichier → Relocaliser les photos…**. Après une interruption, la récupération peut proposer un instantané. Le délai de sauvegarde de récupération se règle dans **Préférences**. Les placements, développements et masques modifiés sont conservés dans le projet courant dès leur modification, puis sur disque avec **Enregistrer**.

## Planches, cadres, grilles et pagination

- **Page → Format, marges et repères…** définit papier, orientation, marges utiles, gouttières, fond, sécurité, fond perdu, chevauchement et repères. La zone imprimable se règle ou se lit depuis le pilote. Les repères de coupe suivent les cadres.
- **Grille…** propose les lignes et colonnes, tailles physiques exactes, distribution intelligente, largeur ou hauteur uniforme, côté long ou court uniforme et disposition libre. Fixe le rapport d’une zone pour préserver des proportions particulières. Vérifie la capacité obtenue avant de paginer.
- Choisis un **Modèle** ou crée une **zone libre**. **Subdiviser…** divise une zone en lignes et colonnes. **Fusionner** combine les zones contiguës et conserve la première photo placée lorsqu’il y en a plusieurs. Enregistre le résultat comme modèle pour retrouver la géométrie et les cadres.
- Le bouton **Paginer** applique le mode du projet. **Auto** répartit les photos, **Manuelle** conserve le placement géré par toi et **Hybride** complète les zones libres autour des placements manuels et protégés. Vérifie l’ordre et les répétitions dans Photos. Les boutons de page et le menu **⋯** servent à naviguer, dupliquer, déplacer et supprimer une feuille.
- Glisse une photo vers une zone pour la remplir. Lors d’un dépôt multiple, la première vise la zone et les autres utilisent les places disponibles. **Composer la sélection** utilise les zones libres de la page active et prolonge sur les feuilles nécessaires. **Ajouter en calques** crée des zones libres pour les éléments sélectionnés. En glissant depuis la bande, **Maj** crée un calque au-dessus.

## Placement, transformations et groupes

- Clique sur le contenu d’une forme pour la sélectionner. `Ctrl+clic` ajoute ou retire une zone ou un groupe. Tu peux aussi choisir plusieurs éléments dans **Calques…**, même si un calque est recouvert. Glisse le contenu pour déplacer, la poignée inférieure droite pour redimensionner, `Alt` avant le glissement pour déplacer l’image dans le cadre et `Maj` avant un glissement sur la feuille pour échanger deux photos.
- Le volet **Zone** affiche X, Y, largeur, hauteur, rotation, opacité, fusion et contour. Une modification valide s’applique automatiquement à la sélection modifiable. Elle reste visible quand tu sélectionnes une autre forme. `Entrée` valide immédiatement un champ. En cas de valeur invalide, un message indique le problème et la dernière valeur valide reste appliquée. Les zones verrouillées sont préservées.
- Le sélecteur **mm / px** utilise les pixels de la planche au DPI d’impression par défaut. À 300 DPI, 300 px valent 25,4 mm. Les flèches ajustent la valeur d’un pixel en mode px. X et Y déplacent l’ensemble. Largeur et hauteur ajustent l’enveloppe en conservant la disposition relative. **Même taille par calque** applique les dimensions à chaque zone. **Conserver les proportions** couple les deux axes.
- La rotation du volet **Zone** tourne l’ensemble du calque autour de son cadre. **Image dans le cadre** ajuste le contenu. Choisis **Remplir** pour masquer le débordement ou **Ajuster** pour montrer toute l’image. Règle zoom, décalage, miroir ou ancrage pour retrouver les parties masquées. **Placement de la photo…** donne aussi accès au recadrage explicite et à la taille originale.
- **Cadre et masque avancés…** règle le passe-partout, la fenêtre photo, la bordure, l’arrondi, le rapport et la légende. Le cadre peut utiliser un tracé SVG simple. Pour conserver une bordure ou le fond autour d’une découpe, active **Afficher le cadre**. Les champs Fond et Trait acceptent les codes hexadécimaux et la palette.
- Sélectionne au moins deux formes et choisis **Grouper**. Un clic sur l’une sélectionne son groupe. Le menu **Composition**, le clic droit et le volet **Zone** affichent **Dégrouper** tant que la sélection contient un membre. Dégrouper dissocie toutes les zones du groupe et conserve leurs placements. **Aligner et distribuer…** applique des alignements ou une distribution régulière à la sélection.

## Superposition, contours et aimants

- **Superposition** autorise le recouvrement des zones. Dans **Calques…**, le haut de la liste correspond au premier plan. Monte ou descends les calques dans **Zone**. Verrouille une zone avant de travailler sur les autres.
- **Net** conserve le contour franc. **Fondu doux** rend progressivement le bord transparent. **Spray** disperse cette transparence en grains. La transition se règle en mm ou en pixels de planche. Place un autre calque sous le bord pour obtenir un raccord visible. Opacité et fusion mélangent la couche avec ce qui se trouve dessous. Essaie Produit, Écran, Incrustation ou Différence.
- **Aimants…** règle l’accrochage des contours, l’alignement des centres et bords X/Y, la grille et la portée en pixels écran. Le cyan indique une référence et le vert le bord actif. Maintiens `Alt` après le début du déplacement pour suspendre l’aimant pendant ce geste.
- Pour raccorder deux arêtes, ouvre **Arêtes** (`A`), clique deux zones puis **Coller ces deux arêtes…**. Les numéros suivent l’ordre des clics. **Aimants… → Sens du raccord** décide laquelle pivote et laquelle reste fixe. L’inspecteur montre les coordonnées, l’angle, la longueur et le rang Z. Utilise les milieux, les points cliqués ou les extrémités pour des droites. La tangente locale sert de référence sur une courbe. Écart positif pour la gouttière, zéro pour le contact, négatif pour le recouvrement. `Échap` quitte l’outil.

## Recadrage, masques et variantes de découpe

1. Dans **Photos** ou **Ajuster**, ouvre **Découpe…**. **Auto · marges** recherche les bords et aplats. **Auto · capture d’écran** tolère les barres d’interface. Vérifie l’aperçu et utilise les poignées si nécessaire. Tu peux aussi recadrer plusieurs photos depuis le menu Photos.
2. Avec **Recadrer**, trace ou déplace le rectangle, ajuste les huit poignées et choisis éventuellement un rapport 1:1, 4:5, 3:2 ou 16:9. Les valeurs en pourcentage permettent une saisie précise. **Image entière** rétablit le cadrage complet.
3. Dans **Masques**, ajoute un rectangle, carré, cercle, ellipse, étoile, nuage, grains, hexagone, cœur, diamant ou tracé libre. Déplace, redimensionne, pivote et règle les branches ou l’arrondi. Empile les masques en ajout, soustraction ou intersection. Change l’ordre si le résultat booléen doit changer.
4. **Ajouter en fin de bibliothèque** crée une variante à la suite des autres images. **Modifier la découpe existante** édite l’entrée courante. **Créer une découpe par masque** sépare les formes additives. Les espaces découpés sont transparents et les variantes restent accessibles avec le filtre **Découpes**.

## Générateur mathématique de motifs

- Sélectionne une forme et ouvre **Générer un motif…**. Choisis des bandes, une mosaïque, des formes imbriquées, une spirale ou une rosace. Les exemples et le menu **Insérer…** aident à composer des formules modifiables. L’aperçu valide le calcul avant sa pose.
- `i` commence à 1, `n` est le nombre de zones et `t` évolue de 0 à 1. Combine `+ - * / % ^` et les parenthèses. Utilise le point pour les décimales. `pi`, `tau`, `phi`, `e`, `silver` et `goldenangle` sont des constantes. `fib`, `lucas`, `sqrt`, `cbrt`, `pow`, `exp`, `log`, `log2`, `sin`, `cos`, `tan`, `sind`, `cosd`, `atan`, `triangle`, `abs`, `sign`, `floor`, `ceil`, `round`, `fract`, `min`, `max`, `hypot`, `mod`, `clamp` et `mix` sont disponibles dans **Aide formules**.
- `fib(i)+mod(i,3)` module des bandes. `1+.4*cos(t*tau)` produit des tailles ondulées. `fract(i*phi)` réordonne une mosaïque. `i*goldenangle` fixe une rotation de spirale. Le champ d’ordre trie les morceaux ou définit l’angle des formes selon la géométrie. Les mosaïques ont une formule de largeur des colonnes.
- Dans **Mesures de référence**, saisis la largeur imprimée, la gouttière et le pas. Pour six bandes Fibonacci, un pas de 3 mm donne 3, 3, 6, 9, 15 et 24 mm lorsque la découpe est placée à la largeur de référence et imprimée à 100 %.
- **Appliquer le motif** garde le montage dans une découpe. **Créer les morceaux** ajoute les éléments séparés. **Enregistrer** garde le modèle, sa forme et ses formules. Le format `.cadrapattern` permet de l’échanger. Les favoris remontent dans la liste. Un motif peut contenir jusqu’à 48 zones.

## Développement et comparaison

- Ouvre **Ajuster** en double-cliquant une photo. Depuis **Photos**, la portée **Nouvelle version · bibliothèque** ajoute une entrée à la première retouche. Les retouches suivantes modifient cette version. Choisis **Cette occurrence** pour un placement ou **Source partagée** pour toutes ses utilisations. Les portées plus précises prennent le dessus dans l’ordre document, groupe, source, occurrence.
- Tourne l’image entière avec **↶ 90°** et **↷ 90°**. La rotation d’une occurrence agit sur son contenu et le cadre masque le débordement en composition. Les commandes sous **Zone → Image dans le cadre** restent disponibles pour modifier l’ajustement.
- Le volet affiche les réglages essentiels de **Lumière**, **Couleur** et **Détail**. Coche **Réglages avancés** pour retrouver tous les curseurs. **Dessin…** figure dans la barre d’outils. **Plus…** contient les autres modes AUTO, les courbes, l’argentique et les presets. Les champs numériques permettent la saisie précise. Un double-clic sur un curseur rétablit sa valeur neutre.
- **AUTO NATURAL** propose une correction éditable. **AUTO…** donne accès aux autres styles, à l’intensité et aux options de balance. Le lot analyse séparément chaque image. Il conserve la possibilité d’ajuster chaque résultat manuellement.
- Utilise **Côte à côte**, **Séparateur** ou maintiens **Original**. Glisse directement la ligne ou utilise ses flèches clavier. **Inverser les côtés** change l’ordre de comparaison.

## LUTs, argentique, presets et épreuve

- **LUTs…** charge la sélection livrée et le dossier personnel lorsque le catalogue local est accessible. Importe un `.cube` 1D ou 3D, un `.3dl`, un HaldCLUT PNG ou un ZIP accepté par le chargeur. Choisis un classement ou un favori, dose l’intensité et règle l’ordre par rapport à la correction. Une LUT technique conçue pour un signal caméra attend cet espace d’entrée.
- Le catalogue classé est fourni à côté de l’application. Tu peux utiliser **Lancer CADRA avec les LUTs.cmd** ou définir `CADRA_LUT_ROOT` pour pointer vers une autre bibliothèque. Une LUT utilisée dans le projet est incorporée lors de l’enregistrement.
- **Argentique…** applique une simulation couleur, monochrome, instantanée ou optique. Dose son intensité. **Presets…** rappelle un ensemble de réglages et permet l’import/export `.cadrapreset`. **Copier / Coller le développement** transfère les réglages retenus vers d’autres photos ou occurrences. Une variante garde un état nommé dans le projet.
- Dans **Profil ICC d’épreuve…**, choisis le profil du support pour simuler sa réponse à l’écran. Le profil écran Windows est distinct. Pour les exports image, un profil RVB peut convertir les couleurs et accompagner le fichier.

## Effets créatifs et annotation

- **Effets…** propose négatif, cartes de deux à quatre tons, teinte, dégradé, postérisation, trame, nacre, irisé, diamant holographique, paillettes et prisme. Règle l’intensité, l’échelle et l’angle. Les couleurs hexadécimales personnalisent les cartes de tons. Un dégradé `#AARRGGBB` définit aussi l’alpha.
- Dans **Dessin…**, choisis pinceau, feutre, crayon, pastel, brosse sèche, aérosol, tampon ou clone. Ajuste la taille, l’opacité, la pointe et le nuancier. Les tons directs et matières sont simulés en RVB.
- **Alt+clic** fixe la source du tampon de clonage. La sélection rectangulaire limite le remplissage et les actions suivantes. La gomme efface l’annotation et révèle la photo. Trace le dégradé entre deux points. Pour le texte, saisis la légende et clique pour la placer. Tu peux annuler chaque trait, puis utiliser **Appliquer le dessin** pour conserver la recette à la portée courante.
- L’atelier affiche le recadrage et le masque de la découpe. Pour une mosaïque, dessine sur l’image source. Les traits suivent les tuiles qui utilisent les parties dessinées. Pour un placement verrouillé, **Ajouter le dessin à la bibliothèque** crée une version de la photo source avec le dessin.

## Impression, papier et calibration

1. Ouvre **Imprimer** (`Ctrl+P`), puis **Imprimante et papier…**. Sélectionne la file Windows, le format, le support, la qualité, la couleur et le mode recto verso parmi les options effectivement annoncées par le pilote. **Pivoter à 90° · papier portrait** tourne les pages paysage pour le tirage, sans modifier la composition.
2. Choisis **Taille réelle (100 %)** pour conserver les mesures, **Ajuster à la zone imprimable** pour mettre toute la feuille à l’échelle ou **Réduire si nécessaire** pour conserver la taille réelle tant que possible. Vérifie le centrage, les avertissements de rognage, les fichiers manquants et la résolution effective.
3. Utilise **Toutes les pages** pour contrôler les feuilles. **1:1** correspond à la taille écran calculée à partir des DPI Windows et de l’étalonnage. Un double-clic revient à **Ajuster** pour corriger une photo. Le bouton **Retour à l’impression** régénère l’aperçu.
4. Dans **Imprimer les pages…**, saisis une plage comme `1,3-5`. Les boutons **Impaires** et **Paires** séparent les passages d’un recto verso manuel. Vérifie le sens de réinsertion pour ta file. Le dialogue CADRA demande la confirmation avant d’envoyer les pages.

**Calibrer…** crée une mire PDF pour le papier courant. Imprime à 100 %, mesure les repères et renseigne les écarts. La correction se mémorise par file et taille de papier. Utilise la surface imprimable mesurée par le pilote lorsque disponible. Une feuille A4 et le format 4 × 6 pouces ont des dimensions physiques différentes.

## Exporter et transmettre

- **Fichier → Exporter les planches…** crée un PDF multipage ou des PNG, JPEG et TIFF. Choisis la plage, le DPI, le fond et les repères. Une plage de plusieurs images génère un dossier numéroté. Le JPEG propose un réglage de qualité. Pour les images, tu peux choisir un profil ICC RVB.
- Les sorties utilisent le placement, les masques, le développement et le dessin. La géométrie des repères et des cadres compatibles reste vectorielle dans le PDF. Les calques à contour progressif sont incorporés comme images transparentes. Ouvre le PDF avant de l’imprimer et choisis 100 % dans le lecteur si tu veux conserver les mesures.
- Pour continuer les retouches sur un autre poste, enregistre une **copie portable** `.cadra`. Exporte séparément un modèle de planche, un motif `.cadrapattern` ou un preset `.cadrapreset` si tu veux partager uniquement cette recette.

## Extensions, éditeur externe et préférences

- Le menu **Extensions** gère les manifestes de filtres `.cadra-plugin.json`, leur activation et le diagnostic. L’API `.NET CADRA v1` travaille avec une copie et réimporte un résultat vérifié. L’adaptateur G’MIC attend ton exécutable local. Les extensions externes s’exécutent avec les permissions de ton compte Windows.
- **Éditeur externe…** ouvre une version PNG de travail. **Réimporter la version externe** crée une photo supplémentaire. **Importer un preset XMP…** traduit un sous-ensemble des réglages Camera Raw et affiche ce qui a été importé ou ignoré.
- Dans **Édition → Préférences…**, règle l’échelle de l’interface, le dossier initial, le nombre de projets récents, la réouverture, la récupération, la profondeur d’historique, l’étalonnage écran, le DPI d’impression, le pas de grille et le sens du raccord. **Affichage → Espaces de travail…** gère les dispositions nommées.

## Raccourcis

- `Ctrl+N` nouveau projet, `Ctrl+O` ouvrir, `Ctrl+I` importer, `Ctrl+S` enregistrer, `Ctrl+Maj+S` enregistrer sous, `Ctrl+P` préparer l’impression.
- `Ctrl+Z` annuler, `Ctrl+Y` ou `Ctrl+Maj+Z` rétablir, `Ctrl+A` tout sélectionner, `Ctrl+D` dupliquer, `Ctrl+C` copier, `Ctrl+V` coller, `Ctrl+X` couper une zone, `Suppr` retirer la photo ou l’élément selon l’espace actif.
- `A` inspecter les arêtes dans Composer, `Échap` quitter l’outil ou désélectionner, `F1` ouvrir le manuel, `F11` plein écran, `Page précédente / suivante` naviguer.
- Molette pour le zoom, bouton du milieu et glissement pour déplacer la vue. `Ctrl+clic` étend la sélection du canevas. Les flèches ajustent les champs du volet Zone et déplacent la poignée du comparateur quand elle a le focus.

## Dépannage

- **Une image apparaît manquante.** Relocalise le fichier, ou utilise la copie portable en déplaçant le projet. Vérifie que Windows peut décoder son format.
- **Un champ refuse sa valeur.** Vérifie les limites de la page, l’activation de Superposition, les dimensions du cadre et le verrouillage de la zone. En mode px, saisis un entier. Les dernières valeurs valides restent visibles.
- **Le raccord déplace l’autre calque.** Vérifie le sens dans Aimants. La première arête désigne la zone 1. Les labels Mobile et Référence et les couleurs précisent le rôle avant validation.
- **Le tirage est plus petit ou rogné.** Compare la taille réelle et la zone imprimable, puis vérifie les réglages du pilote. Mesure une mire pour distinguer l’échelle du pilote du placement CADRA.
- **Le catalogue de LUTs manque.** Vérifie la racine locale ou lance CADRA avec le dossier classé à côté. Une LUT technique peut donner des couleurs inattendues si l’entrée est différente de celle prévue.
- **Un rendu ou un module échoue.** Ouvre **Aide → Diagnostic et journal…** pour voir la version, le profil local, la file active et les dernières erreurs. Tu peux désactiver le module et reprendre depuis les réglages du projet.
