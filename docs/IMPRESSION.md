# Imprimer et exporter des planches

Ouvrez **Imprimer** ou utilisez `Ctrl+P`. **Imprimante et papier…** expose les formats, supports, qualités, couleurs et modes recto verso que la file Windows déclare. **Options du pilote Windows…** donne accès aux préférences du constructeur. Le dialogue règle le ticket. L’envoi commence depuis **Imprimer les pages…** dans CADRA, après confirmation.

**Pivoter à 90° · papier portrait** demande l’orientation portrait au pilote et tourne les pages paysage vers la droite pour ce tirage. Les pages déjà en portrait conservent leur orientation. Vérifiez l’échelle, la zone imprimable et les repères sur l’aperçu. Cliquez à nouveau pour désactiver le pivot. **Imprimante et papier…** permet de choisir l’orientation du papier.

- **Taille réelle (100 %)** conserve les dimensions de la planche et sa position, avec centrage facultatif.
- **Ajuster à la zone imprimable** centre et redimensionne la feuille entière. L’échelle calculée s’affiche avant l’envoi.
- **Réduire si nécessaire** conserve la taille réelle tant que les cadres et repères tiennent. Si une réduction est nécessaire, CADRA centre la feuille réduite.

L’aperçu montre le papier du pilote. Il indique les cadres et repères rognés, les fichiers manquants et les photos sous le seuil de résolution effective. La zone ombrée correspond à l’extérieur de la surface imprimable. Décochez **Afficher la zone imprimable** pour voir les pixels du tirage avec le rognage appliqué. **Toutes les pages** affiche des miniatures calculées avec les mêmes paramètres. **1:1** utilise l’échelle des DPI Windows et le facteur réglable dans les préférences. Calibrez ce facteur avec une règle à l’écran si vous mesurez la planche.

Double-cliquez sur une photo pour ouvrir **Ajuster**. Après modification, **Retour à l’impression** régénère l’aperçu. Un simple clic sélectionne la photo pour la commande de cadrage. Saisissez par exemple `1,3-5` pour imprimer les pages 1, 3, 4 et 5. Les raccourcis **Impaires** et **Paires** permettent de préparer les deux passages d’un recto verso manuel. Vérifiez le sens de réinsertion sur votre pilote et votre imprimante.

## HP DeskJet 3762

La référence CADRA en portrait retient 3 mm en haut et sur les côtés et 12,7 mm en bas. La zone mesurée par le pilote passe en priorité. Sur les files de la série 3700, la zone A4 mesurée est proche de 204,08 × 281,34 mm. Deux A5 exacts côte à côte débordent de la zone A4. Le format américain 4 × 6 pouces mesure 101,6 × 152,4 mm. CADRA affiche les dimensions réellement validées par le pilote.

HP indique les formats A4 et A6, le recto verso manuel via le pilote, l’A4 de 60 à 90 g/m², les cartes HP jusqu’à 200 g/m² et le papier photo HP 10 × 15 cm jusqu’à 300 g/m². La 3762 imprime avec des marges. Le poids autorisé dépend du support et du format. [Spécifications HP DeskJet 3762](https://support.hp.com/gb-en/product/product-specs/hp/model/23045185)

## Mire et épreuve écran

**Calibrer…** enregistre une mire PDF sur le format actif avec des repères de 10, 50 et 100 mm selon la place disponible. Imprimez la mire à 100 % depuis le lecteur PDF. Renseignez les longueurs mesurées et le décalage du cadre. CADRA mémorise les corrections de position et d’échelle par file et dimensions du papier.

Chargez un profil dans **Épreuve ICC…**, puis activez la simulation dans **Imprimante et papier…**. L’épreuve réalise une conversion aller-retour WIC à l’écran. Le tirage transmet la composition sRGB au pilote. Le profil écran Windows peut être activé séparément.

## Exporter

**Fichier → Exporter les planches…** crée un PDF multipage ou des images PNG, JPEG et TIFF. Choisissez les pages, les DPI et le fond. Pour plusieurs images, CADRA crée un dossier de lot numéroté. Pour les images, un profil ICC RVB peut convertir les pixels et être intégré au fichier. Le PDF conserve les traits de coupe, cadres et légendes de cadre en vecteurs lorsque le moteur le permet. Les photos sont décodées depuis les sources à la résolution utile à la composition.
