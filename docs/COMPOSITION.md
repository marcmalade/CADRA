# Assembler des masques et des calques

Prépare les silhouettes dans **Photos → Découpe…**. Dans la bibliothèque, **Ajouter en calques** pose la sélection sur la planche active. Depuis la bande de photos, glisse une découpe sur une partie libre de la feuille. Maintiens **Maj** pendant le dépôt pour ajouter un calque au-dessus des autres. Un dépôt ordinaire dans une zone la remplit.

## Ajuster la sélection dans le volet Zone

Sélectionne un calque ou plusieurs avec **Ctrl+clic**. Les champs **X**, **Y**, **Largeur** et **Hauteur**, les curseurs de rotation et d’opacité, les fusions et les couleurs du cadre apparaissent directement à droite. Un tiret signale un réglage différent d’un calque à l’autre. Chaque modification valide s’applique à toute la sélection modifiable et reste dans le projet ouvert quand tu changes de sélection. **Entrée** valide immédiatement un champ. Un glissement de curseur se rétablit en une seule annulation.

- **mm / px** change l’unité des coordonnées et des dimensions. Un pixel correspond à `25,4 / DPI` millimètres au DPI d’impression par défaut des préférences. Les touches **↑ / ↓** dans un champ pixel ajustent d’un pixel.
- **X / Y** déplacent la sélection ensemble. **Largeur / Hauteur** redimensionnent l’ensemble en gardant la disposition relative. Coche **Même taille par calque** pour saisir une dimension individuelle et garder les origines relatives. **Conserver les proportions** applique la même échelle aux deux axes. Si tu renseignes les deux dimensions, la largeur fixe l’échelle.
- **Fond** et **Trait** acceptent un code hexadécimal ou une couleur de la palette. **Afficher le cadre** rend ces attributs visibles autour d’une découpe transparente. **Image dans le cadre** donne accès à l’ajustement, au zoom, au miroir, aux décalages et à l’ancrage.
- Depuis une photo placée, ouvre **Ajuster** et utilise **↶ 90°** ou **↷ 90°** à la portée **Cette occurrence** pour pivoter le contenu dans son cadre. **Remplir** masque le débordement. **Ajuster** montre l’image entière. Le cadrage visible se règle ensuite par les décalages ou par `Alt` et un glissement dans la planche.
- **Grouper** associe plusieurs zones. Quand un membre est sélectionné, **Dégrouper** apparaît dans **Composition**, dans le menu du clic droit et dans le volet **Zone**. Le dégroupement conserve les positions et l’aspect de chaque calque.

## Déplacer et aimanter

- Dans **Composer**, glisse le contenu du calque pour le déplacer. La poignée du cadre reste disponible pour redimensionner la zone. **Ctrl+clic** permet de déplacer plusieurs calques ensemble, en prenant la forme cliquée comme référence.
- **Aimants…** règle séparément le contact des contours, l’alignement horizontal et vertical des extrémités et des centres, et la grille. Les repères cyan indiquent la référence. Le vert indique l’arête déplacée. La portée de capture se règle à l’écran et reste comparable en changeant de zoom. Maintiens **Alt** après le début d’un déplacement pour suspendre les aimants pendant ce geste.
- Avec **Superposition**, les calques peuvent se recouvrir et les boîtes de deux silhouettes irrégulières peuvent se croiser. C’est utile pour imbriquer des triangles, des pièces découpées ou un contour avec un trou.

## Raccorder deux arêtes avec précision

Ouvre **Arêtes** ou presse **A**. La première arête cliquée appartient à la **zone 1** et la seconde à la **zone 2**. Dans **Aimants…** ou **Préférences**, choisis **Zone 1 vers zone 2** ou **Zone 2 vers zone 1**. Le vert indique le calque mobile, le cyan la référence. Le panneau affiche les coordonnées sur la planche en millimètres, les extrémités, la longueur, l’angle et la position **Z** dans la pile. Sur une courbe, il affiche la tangente locale au point cliqué.

Clique **Coller ces deux arêtes…**. Pour deux côtés droits, choisis les milieux, les extrémités ou les points cliqués. CADRA fait pivoter et translate le calque mobile pour faire coïncider ces points. À `0` les bords se touchent. Une valeur positive crée une gouttière. Une valeur négative crée un recouvrement. Sur les courbes, le contact porte sur les tangentes aux points cliqués. La coïncidence d’un arc entier dépend de la géométrie des deux courbes.

**Échap** quitte l’inspection. **Annuler** rétablit le placement complet en une opération.

## Mélanger les calques et les contours

Dans le volet **Zone**, les réglages sous **Aspect** portent sur les occurrences sélectionnées, avec aperçu sur la planche pendant l’édition.

- **Net** garde l’arête franche. **Fondu doux** réduit progressivement l’opacité près du bord. **Spray** disperse la transparence en grains autour du contour, avec une répartition reproductible à l’export. La largeur de transition se règle en millimètres.
- L’opacité et les modes **Produit**, **Écran**, **Incrustation**, **Obscurcir**, **Éclaircir** et **Différence** mélangent le calque avec les éléments du dessous. Active le fond de cadre si tu veux conserver le passe-partout, la bordure ou la légende. Une découpe préparée a un fond transparent par défaut.
- **Calques…** permet de sélectionner un élément masqué par un autre. **Monter**, **Descendre**, **Au premier plan** et **À l’arrière-plan** règlent la pile. Pour créer un raccord doux, place le calque avec le contour fondu au-dessus d’un calque qui se prolonge dessous.

Les exports et l’impression conservent la rotation du calque, la pile, les fusions et les effets de contour. Les repères d’aimantation appartiennent à l’éditeur. Les repères de coupe du tirage suivent les cadres et évitent les zones occupées. Le PDF incorpore les calques à contour progressif sous forme d’images avec transparence.
