# Développement dans CADRA

Double-cliquez sur une photo de la planche pour ouvrir **Ajuster**. L’inspecteur **Développer** donne accès aux quatre réglages rapides sur le canevas. Une photo ouverte depuis la bibliothèque utilise **Nouvelle version · bibliothèque** par défaut. La première retouche ajoute une entrée à la fin du projet et les réglages suivants travaillent sur cette entrée. **Cette occurrence** garde le réglage dans le cadre sélectionné. **Source partagée** l’applique à toutes les utilisations de la photo. Un groupe de zones et le document peuvent fournir des réglages communs. Pour une même propriété, l’ordre de priorité est document, groupe, source, occurrence.

Dans **Ajuster**, **↶ 90°** et **↷ 90°** pivotent l’image entière. Sur une occurrence, le cadre reste en place et masque le débordement. **Zone → Image dans le cadre** permet de repositionner le contenu ou de choisir **Ajuster** pour le voir en entier. Le volet de développement présente d’abord Lumière, Couleur et Détail. **Dessin…** figure dans la barre d’outils. **Réglages avancés** affiche les autres paramètres et **Plus…** donne accès aux courbes, à l’argentique et aux presets.

Les curseurs affichent la valeur effective. Une saisie numérique précise ou un geste sur le curseur produit une modification annulable. Le double-clic remet un paramètre à sa valeur neutre. Les cases d’activation, les réinitialisations par section et l’historique de la portée permettent de revenir à une version antérieure. Une variante est une recette nommée, enregistrée dans le projet. Le comparateur offre côte à côte, séparateur et original temporaire.

**AUTO NATURAL** propose des paramètres modifiables. Les autres modes équilibré, vif, doux et impression sont accessibles dans **AUTO…**. Le traitement mesure la luminance, les percentiles, les couleurs proches du neutre, l’écrêtage et un indicateur de bruit. La marge au percentile 99 borne le gain positif. La balance des blancs automatique est conditionnée à la cohérence chromatique de deux plages lumineuses. L’option de balance peut être désactivée pour une ambiance colorée. Le traitement par lot analyse chaque source séparément. L’intensité AUTO agit sur les paramètres encore rattachés à la proposition. Un réglage repris manuellement sort de cette modulation.

## Chaîne de rendu

Le décodage produit du RVB linéaire à primaires sRGB, en float32 dans le moteur. Skia et WIC lisent les profils incorporés. Les chemins WIC entiers utilisent des composantes 16 bits lorsque le format le permet. Le décodage WebP peut passer par une surface encodée 8 bits si nécessaire. L’orientation EXIF est normalisée avant le développement. Les valeurs hors de la plage sRGB sont conservées pendant les corrections qui le permettent.

La chaîne applique les corrections géométriques, la balance et l’exposition, les niveaux et courbes, la couleur et le mélangeur, le détail local, puis les corrections finales. La LUT opère sur des valeurs sRGB encodées avec son domaine déclaré, avant ou après la correction selon le choix. Le grain est déterministe. Les données d’origine sont conservées et le rendu de composition est calculé depuis la source et la recette. Le PNG et l’impression de la page active gardent la sortie 8 bits sRGB de CADRA.

Une épreuve ICC peut être choisie dans **Réglages → Profil ICC d’épreuve…**. Elle affiche une conversion aller-retour par le profil du support dans **Ajuster** et dans l’aperçu d’impression lorsque l’option y est activée. Le profil écran Windows est une option distincte. La conversion dépend des formats pris en charge par WIC et du profil installé. [Impression et épreuve](IMPRESSION.md)

Les corrections optiques sont manuelles. Les simulations argentiques sont des recettes originales de CADRA. Elles combinent courbes, réponse des noirs, chroma, coloration, grain et réponse locale. Les 24 profils sont répartis entre couleur, monochrome, instantané et caractères optiques. [Effets et dessin](CREATION.md)

## Projets et presets

CADRA 0.5 ouvre les archives v1 à v4 et écrit des archives v5. Chaque LUT utilisée par un réglage, une révision ou une variante est incorporée et vérifiée par SHA-256. Les presets de développement se gèrent dans **Presets…**. Le format d’échange `.cadrapreset` incorpore la LUT utilisée jusqu’à 32 Mio. Le cadrage optique est facultatif. Les coordonnées du cadre et le placement de la photo appartiennent à la composition. Les découpes utilisent un recadrage et des masques réversibles après le développement. [Découpes et motifs](DECOUPES.md)
