# Préparer les découpes

Dans **Photos**, sélectionne une image et ouvre **Découpe…**. La commande est aussi disponible dans **Ajuster** et dans le menu contextuel d’une photo sur la planche.

- **Auto · marges** recherche les aplats et les contours près des bords. **Auto · capture d’écran** tolère des bandes d’interface plus larges et des icônes éparses. Si aucun bord assez net n’est trouvé, l’image entière reste sélectionnée. Vérifie l’aperçu avant de l’ajouter.
- **Recadrer** permet de tracer un rectangle, de le déplacer et de régler ses huit poignées. Le menu de proportions propose notamment 1:1, 4:5, 3:2 et 16:9. Les pourcentages permettent une saisie précise.
- **Masques** propose le rectangle, le carré, l’ellipse, le cercle, l’étoile, le nuage, les grains, un tracé libre et d’autres formes. Déplace ou redimensionne la forme sélectionnée sur l’image. L’angle, le nombre de branches ou de grains et l’arrondi se règlent dans les options précises. Ajoute, soustrais ou intersecte les formes. La liste permet de réordonner ou dupliquer les masques.
- **Ajouter en fin de bibliothèque** crée une entrée indépendante qui partage le fichier source et la sélectionne en ordre du projet. **Modifier la découpe existante** est une action distincte pour mettre à jour cette entrée. **Créer une découpe par masque** sépare les formes additives du montage.

## Générer les motifs

Sélectionne la forme de départ et clique sur **Générer un motif…**. Choisis des bandes, une mosaïque, des formes imbriquées, une spirale ou une rosace. Les exemples fournissent des formules éditables. Les bandes suivent la formule de taille et les mosaïques disposent aussi d’une formule de largeur des colonnes. La formule d’ordre trie les morceaux par valeur. Pour les spirales et rosaces, elle indique l’angle en degrés. Les motifs imbriqués interprètent `1` comme la taille de la forme de départ. Ils peuvent évider un niveau sur deux.

| But | Exemple |
| --- | --- |
| Bandes proportionnelles à Fibonacci | `fib(i)` |
| Bandes croissantes avec alternance | `fib(i) + mod(i,3)` |
| Répartition exponentielle | `exp(2*t)` |
| Hauteurs ondulées | `1 + .4*cos(t*tau)` |
| Permutation d’or | `fract(i*phi)` en formule d’ordre |
| Spirale d’or | `i*goldenangle` en formule d’angle |
| Agrandir les formes imbriquées de 30 % | `1+.3*t` |

`i` commence à 1, `n` désigne le nombre d’éléments et `t` va de 0 à 1. Les opérateurs `+ - * / % ^` sont combinables avec les parenthèses. La saisie décimale utilise le point. Les constantes `pi`, `tau`, `phi`, `e`, `silver` et `goldenangle`, et les fonctions `fib`, `lucas`, `sqrt`, `cbrt`, `pow`, `exp`, `log`, `log2`, `sin`, `cos`, `tan`, `sind`, `cosd`, `atan`, `triangle`, `abs`, `sign`, `floor`, `ceil`, `round`, `fract`, `min`, `max`, `hypot`, `mod`, `clamp` et `mix` sont accessibles dans **Aide formules**.

Le menu **Insérer…** ajoute un opérateur, une constante, une variable ou un exemple de fonction à l’endroit du curseur dans le dernier champ de formule utilisé.

Pour obtenir des bandes de 3, 3, 6, 9, 15 et 24 mm sur une image carrée de 100 mm, choisis six bandes, `fib(i)`, une largeur de référence de 100 mm et un pas de base de 3 mm. Règle la gouttière séparément. Pour conserver ces mesures sur papier, place la découpe à la largeur de référence dans la composition et vérifie l’échelle 100 % de l’aperçu d’impression.

**Appliquer le motif** garde le montage en une découpe. Le projet conserve la formule pour la rouvrir et la modifier. **Créer les morceaux** ajoute les zones comme entrées séparées. **Enregistrer** conserve le modèle et sa forme de départ dans la bibliothèque locale. Les favoris remontent dans la liste. Le format `.cadrapattern` permet l’import et l’export du modèle.

## Composer et imprimer

Dans **Photos**, utilise le filtre **Découpes** puis sélectionne les éléments à placer. **Composer la sélection** remplit les zones libres de la page active, puis crée des planches avec le même modèle si nécessaire. Glisse les découpes vers une zone pour les placer individuellement. Une nouvelle découpe placée utilise le mode **Ajuster** pour préserver toute la silhouette. Le fond de planche apparaît aux endroits transparents. L’aperçu d’impression et les exports utilisent le même rendu.

Utilise **Ajouter en calques** pour composer librement par superposition, raccorder les arêtes et régler les fondus. [Composer avec les calques](COMPOSITION.md)
