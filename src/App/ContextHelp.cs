using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace Cadra;

public static class ContextHelp
{
    public static readonly DependencyProperty HintProperty = DependencyProperty.RegisterAttached("Hint", typeof(string), typeof(ContextHelp));
    public static void SetHint(DependencyObject element, string value) => element.SetValue(HintProperty, value);
    public static string? GetHint(DependencyObject element) => (string?)element.GetValue(HintProperty);

    private static readonly Dictionary<string, string> Actions = new(StringComparer.Ordinal)
    {
        ["new"] = "Crée un projet avec une feuille A4. CADRA vérifie d’abord les modifications du projet ouvert.",
        ["open"] = "Ouvre un projet .cadra existant, lié à des sources ou entièrement portable.",
        ["recent"] = "Rouvre un projet utilisé récemment. Le nombre de projets affichés se règle dans Préférences.",
        ["recentProject"] = "Ouvre ce projet récent. Si des sources ont changé de dossier, utilise Relocaliser les photos.",
        ["save"] = "Écrit le projet courant sur disque. Les ajustements du volet Zone agissent déjà dans le projet ouvert.",
        ["saveAs"] = "Enregistre le projet sous un autre nom ou dans un autre dossier, puis continue dans ce fichier.",
        ["copy"] = "Écrit une copie du projet. Tu continues de travailler sur le document courant.",
        ["portable"] = "Crée un projet autonome avec les octets des photos et les LUTs utilisées, pour le déplacer sur un autre poste.",
        ["close"] = "Ferme le projet courant et revient à une nouvelle planche.",
        ["exit"] = "Ferme CADRA après vérification des modifications en cours.",
        ["import"] = "Ajoute les fichiers image choisis à la bibliothèque du projet. Tu peux aussi glisser des fichiers dans CADRA.",
        ["importFolder"] = "Recherche les images reconnues dans un dossier et ses sous-dossiers.",
        ["relink"] = "Indique un nouveau chemin pour les sources déplacées de ce projet.",
        ["export"] = "Crée un PDF multipage ou des PNG, JPEG et TIFF pour les pages choisies. Règle les DPI, le fond et les repères.",
        ["undo"] = "Annule la dernière opération. Les valeurs successives d’un glissement de curseur constituent un seul geste.",
        ["redo"] = "Rétablit l’opération annulée.",
        ["cutCell"] = "Copie la zone sélectionnée dans le presse-papiers de CADRA puis la retire de la planche.",
        ["copyCell"] = "Copie la géométrie, le cadre et le placement de la zone pour la coller sur une planche.",
        ["paste"] = "Colle une zone copiée ou importe une image issue du presse-papiers lorsque celui-ci en contient une.",
        ["duplicate"] = "Duplique la photo dans Photos ou la zone sélectionnée dans Composer.",
        ["all"] = "Sélectionne toutes les zones de la feuille ou toutes les photos visibles dans la bibliothèque.",
        ["none"] = "Efface la sélection ou quitte l’outil d’arêtes avec Échap.",
        ["preferences"] = "Règle l’interface, le profil de récupération, les dossiers, le DPI, la grille et le sens du raccord.",
        ["composer"] = "Ouvre la planche éditable avec les zones, calques, guides et la bande de photos.",
        ["photos"] = "Affiche les photos et découpes du projet. Filtre, trie et sélectionne les éléments à placer.",
        ["lab"] = "Ouvre Ajuster pour modifier l’image en conservant sa source. Choisis d’abord la portée des corrections.",
        ["print"] = "Ouvre l’aperçu selon le papier et la zone imprimable. L’envoi se règle dans Imprimer les pages.",
        ["panelPage"] = "Affiche les marges, le format, la grille et les modèles de la feuille active.",
        ["panelCell"] = "Affiche les dimensions de la sélection, sa rotation, ses couleurs et les options de calque.",
        ["panelPhoto"] = "Affiche les informations des photos sélectionnées et les actions de bibliothèque.",
        ["developHere"] = "Affiche les corrections rapides du calque photo dans l’inspecteur.",
        ["fit"] = "Replace et ajuste la feuille dans la fenêtre. Le format physique du document reste identique.",
        ["zoomIn"] = "Agrandit la vue de travail autour du centre de la feuille.",
        ["zoomOut"] = "Réduit le zoom de la vue de travail.",
        ["fullscreen"] = "Bascule entre la fenêtre et le plein écran.",
        ["clean"] = "Affiche la planche sans les guides, cadres de sélection et poignées d’édition.",
        ["overview"] = "Affiche les planches sous forme de miniatures. Clique une feuille pour revenir à son édition.",
        ["rulers"] = "Affiche ou masque les règles de composition en millimètres.",
        ["showGrid"] = "Affiche une grille au pas défini dans Préférences. Son aimantation se règle séparément.",
        ["guides"] = "Affiche les emplacements, les marges et le guide de sécurité dans la vue de travail.",
        ["printable"] = "Indique les zones que le pilote peut rogner. Dans Imprimer, la case compare les guides et le rendu rogné.",
        ["snap"] = "Active l’accrochage au pas de grille pendant les déplacements.",
        ["magnets"] = "Règle l’accrochage des bords, centres et axes, sa portée et le sens du raccord des arêtes.",
        ["film"] = "Affiche ou masque la bande de photos à glisser vers la planche.",
        ["inspector"] = "Affiche ou masque le volet de réglages à droite.",
        ["workspacePreset"] = "Enregistre ou rappelle une disposition de l’inspecteur, des vues et de la bande de photos.",
        ["place"] = "Place les photos sélectionnées dans les zones disponibles de la planche.",
        ["cutout"] = "Prépare une découpe par recadrage, masque ou motif. Les variantes s’ajoutent à la bibliothèque.",
        ["autoCutout"] = "Propose un cadrage automatique pour les photos sélectionnées et crée les découpes correspondantes.",
        ["composeSelection"] = "Remplit les zones libres de la page active avec la sélection puis ajoute des pages si nécessaire.",
        ["addPhotoLayers"] = "Ajoute chaque photo sélectionnée comme calque libre à déplacer et superposer.",
        ["photoInfo"] = "Affiche les dimensions et les métadonnées. Modifie le nom et le nombre de répétitions de la photo.",
        ["turnLeft"] = "Pivote l’image de 90° vers la gauche. Dans Ajuster, cette action suit l’occurrence ou la source active et conserve toute l’image.",
        ["turnRight"] = "Pivote l’image de 90° vers la droite. Le cadre masque ce qui dépasse et le contenu reste repositionnable.",
        ["labMore"] = "Ouvre les autres modes AUTO, les courbes, l’argentique, le dessin et les presets.",
        ["favorite"] = "Bascule les favoris de la sélection. Utilise ensuite le filtre Favoris pour les retrouver.",
        ["dupPhoto"] = "Crée une entrée séparée avec la même source et les réglages de la photo.",
        ["photoUp"] = "Avance la photo dans l’ordre du projet utilisé pour la pagination.",
        ["photoDown"] = "Recule la photo dans l’ordre du projet utilisé pour la pagination.",
        ["removePhoto"] = "Retire l’entrée et ses placements du projet. Le fichier source reste sur disque.",
        ["grid"] = "Construit une grille par lignes et colonnes, taille exacte ou distribution uniforme.",
        ["templates"] = "Choisit une géométrie de planche dans la bibliothèque de modèles.",
        ["saveTemplate"] = "Enregistre la géométrie et le style des zones pour les réutiliser sur d’autres feuilles.",
        ["layers"] = "Liste les calques du premier plan à l’arrière-plan. Sélectionne aussi un calque caché par les autres.",
        ["layerStyle"] = "Ouvre le volet Zone pour éditer en direct le placement, l’opacité, la fusion et les contours.",
        ["inspectEdges"] = "Clique deux arêtes pour voir leur angle, leurs coordonnées et préparer leur raccord. Échap quitte l’outil.",
        ["joinEdges"] = "Pivote et translate la zone mobile vers la référence. L’écart détermine contact, gouttière ou recouvrement.",
        ["overlap"] = "Autorise le recouvrement des zones de cette planche, y compris quand les silhouettes s’imbriquent.",
        ["split"] = "Divise la zone active en lignes et en colonnes avec des proportions réglables.",
        ["addCell"] = "Ajoute une zone libre à des coordonnées et dimensions précises.",
        ["bounds"] = "Règle les coordonnées et dimensions dans le volet Zone. Passe de mm à px selon les besoins.",
        ["merge"] = "Fusionne des zones contiguës. CADRA demande confirmation quand plusieurs photos sont placées.",
        ["align"] = "Aligne les bords ou centres des zones sélectionnées, ou répartit leur espacement sur un axe.",
        ["group"] = "Associe les zones sélectionnées. Cliquer un membre permet ensuite de déplacer le groupe.",
        ["ungroup"] = "Dissocie toutes les zones du ou des groupes sélectionnés en conservant leurs placements et réglages.",
        ["dupCell"] = "Crée une zone supplémentaire avec le même cadre et le même placement.",
        ["frontCell"] = "Monte les calques sélectionnés d’un rang vers le premier plan.",
        ["backCell"] = "Descend les calques sélectionnés d’un rang vers l’arrière-plan.",
        ["layerTop"] = "Place la sélection au premier plan et conserve son ordre relatif.",
        ["layerBottom"] = "Place la sélection à l’arrière-plan et conserve son ordre relatif.",
        ["lockCell"] = "Bloque ou libère les déplacements et réglages des zones sélectionnées.",
        ["deleteCell"] = "Retire la zone de la planche. La photo correspondante reste dans la bibliothèque.",
        ["clearPhoto"] = "Vide la zone en conservant son cadre et sa géométrie.",
        ["paginate"] = "Répartit les photos dans les zones en suivant le mode de pagination, l’ordre et les répétitions.",
        ["flow"] = "Choisit la pagination automatique, manuelle ou hybride autour des placements protégés.",
        ["paper"] = "Règle le format, l’orientation, les marges, le fond, la sécurité, le fond perdu et les repères de coupe.",
        ["newPage"] = "Insère une planche vierge au format de la feuille courante.",
        ["dupPage"] = "Duplique la feuille avec ses zones et ses placements.",
        ["deletePage"] = "Retire la feuille active et ses placements de la composition.",
        ["movePageLeft"] = "Décale la feuille active d’un rang vers le début du projet.",
        ["movePageRight"] = "Décale la feuille active d’un rang vers la fin du projet.",
        ["prev"] = "Affiche la planche précédente.",
        ["next"] = "Affiche la planche suivante.",
        ["pageMenu"] = "Ouvre les actions sur la feuille, la pagination et la vue multipage.",
        ["autoNatural"] = "Propose une correction naturelle éditable de la lumière et des couleurs.",
        ["autoOptions"] = "Choisit un style AUTO, son intensité et la balance des blancs. Le lot analyse les sources séparément.",
        ["lutLibrary"] = "Parcourt les LUTs classées ou personnelles. Importe un fichier et règle l’intensité et l’ordre du traitement.",
        ["films"] = "Applique une simulation argentique, monochrome, instantanée ou optique avec intensité réglable.",
        ["presets"] = "Sauve, rappelle, importe ou exporte une recette de développement .cadrapreset.",
        ["curves"] = "Édite les points d’une courbe globale ou par canal de couleur.",
        ["variants"] = "Nomme et rappelle un état de développement dans le projet.",
        ["resetDev"] = "Rétablit les réglages neutres de la portée de développement active.",
        ["creativeEffects"] = "Applique négatif, cartes de tons, dégradés, trames ou effets de matière à la portée active.",
        ["artwork"] = "Ouvre le dessin et le texte sur l’image. Pour un placement verrouillé, le résultat est ajouté à la bibliothèque dans une nouvelle version.",
        ["copyDev"] = "Copie les catégories de développement choisies depuis la portée courante.",
        ["pasteDev"] = "Applique les corrections copiées aux sources ou placements ciblés.",
        ["compareAfter"] = "Affiche l’image développée seule.",
        ["compareSide"] = "Montre l’original et le résultat dans deux panneaux.",
        ["compareSplit"] = "Superpose avant et après avec une séparation à glisser directement sur l’image.",
        ["compareSwap"] = "Permute l’original et le résultat de part et d’autre du séparateur.",
        ["proof"] = "Choisit le profil ICC de simulation pour l’épreuve à l’écran.",
        ["screen"] = "Active la gestion séparée du profil d’écran Windows pour l’aperçu.",
        ["placement"] = "Règle l’ajustement, le cadrage source, le zoom, le miroir et la rotation de la photo dans son cadre.",
        ["frame"] = "Édite forme, passe-partout, bordure, fenêtre photo, légende et tracé SVG du cadre.",
        ["copyPlacement"] = "Copie les paramètres de placement de la photo courante.",
        ["pastePlacement"] = "Applique les paramètres copiés aux zones sélectionnées en conservant leurs sources et développements.",
        ["copyFrame"] = "Copie le style du cadre sélectionné.",
        ["pasteFrame"] = "Applique le style du cadre copié aux zones sélectionnées.",
        ["printSetup"] = "Choisit la file Windows, le format, le papier, la qualité, la couleur et les capacités du pilote.",
        ["printRotate"] = "Oriente le papier en portrait et pivote les pages paysage de 90° vers la droite à l’impression. Cliquez à nouveau pour retirer la rotation.",
        ["printSend"] = "Choisit les pages, copies et options d’envoi. CADRA demande une confirmation avant impression.",
        ["printJobs"] = "Consulte les travaux d’impression et leur état.",
        ["printCalibrate"] = "Génère une mire puis enregistre la correction mesurée pour cette file et ce papier.",
        ["printCrop"] = "Règle le placement de la photo sélectionnée dans l’aperçu d’impression.",
        ["printPrev"] = "Affiche la feuille précédente dans l’aperçu d’impression.",
        ["printNext"] = "Affiche la feuille suivante dans l’aperçu d’impression.",
        ["printOverview"] = "Bascule entre une feuille d’impression et les miniatures des planches.",
        ["printFit"] = "Ajuste le zoom de prévisualisation à la fenêtre.",
        ["printActual"] = "Affiche la taille physique à l’écran d’après les DPI Windows et l’étalonnage de CADRA.",
        ["printZoomIn"] = "Agrandit l’aperçu de la feuille, sans modifier l’échelle du tirage.",
        ["printZoomOut"] = "Réduit le zoom de l’aperçu d’impression.",
        ["plugins"] = "Découvre, installe, active et diagnostique les extensions de filtres locales.",
        ["externalEditor"] = "Ouvre une copie PNG de travail dans l’éditeur externe choisi.",
        ["externalReturn"] = "Réimporte le résultat de l’éditeur externe comme nouvelle photo.",
        ["xmp"] = "Traduit les réglages Camera Raw pris en charge et affiche le rapport d’import.",
        ["help"] = "Ouvre le manuel français. Utilise la recherche pour retrouver un outil ou un réglage.",
        ["manualEn"] = "Opens the complete English user manual with the original French menu labels.",
        ["quickStart"] = "Ouvre le chapitre Prise en main pour composer, ajuster puis exporter une première planche.",
        ["shortcuts"] = "Ouvre le chapitre des raccourcis clavier et souris.",
        ["troubleshoot"] = "Ouvre la rubrique de dépannage pour les sources, les placements, les couleurs et l’impression.",
        ["contextHelp"] = "Affiche ou masque les explications dans cette barre quand tu survoles une commande.",
        ["diagnostic"] = "Affiche la version, le profil de données, la file d’impression et les dernières erreurs.",
        ["credits"] = "Affiche la version de CADRA et les crédits de Seventh Moon Labs."
    };

    private static readonly Dictionary<string, string> Controls = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Fichier"] = "Projets, importation, sauvegarde, export et impression.",
        ["Édition"] = "Historique, presse-papiers, sélection et préférences générales.",
        ["Affichage"] = "Zoom, repères, aimants et disposition de l’espace de travail.",
        ["Photos"] = "Bibliothèque, découpes, favoris et ordre utilisé par la pagination.",
        ["Composition"] = "Grilles, cadres, calques, groupes, aimantation et pagination.",
        ["Réglages"] = "Développement, effets, dessin et placement de la photo dans le cadre.",
        ["Impression"] = "Zone imprimable, aperçu, envoi vers l’imprimante et export des planches.",
        ["Extensions"] = "Filtres locaux, éditeur d’image externe et import XMP.",
        ["Aide"] = "Manuels français et anglais, raccourcis, information contextuelle et diagnostic.",
        ["X"] = "Distance horizontale depuis le bord gauche du papier. La sélection se déplace ensemble.",
        ["Y"] = "Distance verticale depuis le haut du papier. La sélection se déplace ensemble.",
        ["Largeur"] = "Largeur de la sélection. Même taille par calque applique cette valeur à chaque zone.",
        ["Hauteur"] = "Hauteur de la sélection. Même taille par calque applique cette valeur à chaque zone.",
        ["Rotation (°)"] = "Pivote chaque calque sélectionné autour de son cadre. Les changements valides s’appliquent directement.",
        ["Opacité (%)"] = "À 100 % le calque est opaque dans sa silhouette. Baisse la valeur pour révéler les couches en dessous.",
        ["Transition"] = "Largeur physique de la zone de fondu ou de spray au bord du masque.",
        ["Fusion"] = "Choisit comment les pixels du calque se mélangent à ceux qui se trouvent dessous.",
        ["Contour"] = "Choisis un bord net, un fondu progressif ou une transparence en spray.",
        ["Afficher le cadre"] = "Affiche les couleurs du cadre, son trait et sa légende autour de la découpe.",
        ["Fond du cadre"] = "Couleur du fond. Saisis un code hexadécimal ou choisis une couleur dans la palette.",
        ["Trait du cadre"] = "Couleur de la bordure. Règle aussi son épaisseur si tu veux la rendre visible.",
        ["Épaisseur du trait"] = "Largeur de la bordure. Une valeur de zéro donne un cadre sans trait.",
        ["Image dans le cadre"] = "Déplie l’ajustement, le miroir, le zoom, les décalages et l’ancrage de la photo.",
        ["Ajustement"] = "Choisis si la photo remplit le cadre, y tient intégralement, utilise un crop ou conserve sa taille d’origine.",
        ["Ancrage"] = "Détermine le côté ou le coin auquel la photo est alignée dans son cadre.",
        ["Zoom image (%)"] = "Agrandit ou réduit le contenu sans déplacer ni redimensionner son cadre.",
        ["Décalage X"] = "Déplace la photo horizontalement à l’intérieur du cadre.",
        ["Décalage Y"] = "Déplace la photo verticalement à l’intérieur du cadre.",
        ["Portée des réglages"] = "Depuis la bibliothèque, Nouvelle version crée une entrée à la première retouche. Source partagée répercute les changements dans les placements.",
        ["Exposition (EV)"] = "Déplace la luminosité globale par pas d’exposition. +1 EV double la lumière linéaire.",
        ["Luminosité"] = "Ajuste la clarté générale de l’image développée.",
        ["Contraste"] = "Augmente ou réduit l’écart entre les tons sombres et clairs.",
        ["Hautes lumières"] = "Ajuste les tons proches des zones claires. Utilise la comparaison pour contrôler les détails.",
        ["Ombres"] = "Éclaircit ou assombrit la partie sombre de l’image.",
        ["Blancs"] = "Règle l’extrémité claire de l’échelle tonale.",
        ["Noirs"] = "Règle l’extrémité sombre de l’échelle tonale.",
        ["Gamma"] = "Redistribue les tons intermédiaires entre les extrémités de l’image.",
        ["Saturation"] = "Ajuste l’intensité des couleurs. Une réduction maximale rapproche l’image du monochrome.",
        ["Vibrance"] = "Modifie en priorité le rendu des couleurs moins saturées.",
        ["Palette"] = "Choisis un échantillon de couleur pour ce champ. La valeur hexadécimale reste modifiable.",
        ["Navigation des pages"] = "Choisis la feuille active parmi les pages du projet.",
        ["Page de composition"] = "Glisse une zone pour la déplacer, sa poignée pour la redimensionner et utilise Ctrl+clic pour étendre la sélection.",
        ["Bande de photos"] = "Glisse une vignette sur la planche. Maintiens Maj au dépôt pour créer un nouveau calque au-dessus.",
        ["Bibliothèque de photos"] = "Sélectionne les originaux ou découpes à développer, placer, dupliquer ou mettre en favori.",
        ["Origine du placement"] = "Les mesures partent de l’angle supérieur gauche du papier.",
        ["Sens du raccord"] = "Les zones 1 et 2 suivent l’ordre des clics. La première nommée se déplace vers l’autre.",
        ["Formule de taille"] = "Calcule la taille de chaque morceau avec i (rang), n (total) et t (progression). Exemple fib(i).",
        ["Formule de largeur des colonnes"] = "Calcule les proportions des colonnes de la mosaïque. Exemple 1+mod(i,3).",
        ["Formule d’ordre ou d’angle"] = "Trie les morceaux par résultat ou définit un angle. Essaie fract(i*phi) ou i*goldenangle.",
        ["Largeur imprimée de référence"] = "Largeur physique de la découpe sur la planche. Elle sert à convertir les dimensions du motif en mm.",
        ["Pas de base en millimètres"] = "Facteur physique appliqué aux résultats de taille. Fibonacci avec un pas de 3 mm donne 3, 3, 6 et 9 mm.",
        ["Auto · marges"] = "Recherche les bords et bandes uniformes autour de l’image.",
        ["Auto · capture d’écran"] = "Tente de retirer les barres d’interface et les grandes bandes d’une capture.",
        ["Recadrer"] = "Trace un nouveau cadre et ajuste-le avec ses poignées.",
        ["Combinaison du masque"] = "Ajoute la forme, soustrais-la du montage ou conserve uniquement leur intersection.",
        ["Générer un motif…"] = "Répète la forme en bandes, mosaïque, spirale, rosace ou sous forme de motifs imbriqués.",
        ["Créer les morceaux"] = "Ajoute chaque zone résultante séparément à la bibliothèque pour un placement indépendant.",
        ["Appliquer le motif"] = "Garde le montage entier dans la découpe et conserve la recette de génération.",
        ["Appliquer le dessin"] = "Enregistre les annotations dans la recette de développement à la portée sélectionnée.",
        ["Ajouter le dessin à la bibliothèque"] = "Ajoute une copie de la photo source avec ses traits en fin de bibliothèque."
    };

    public static string? ForAction(string action) => Actions.GetValueOrDefault(action);

    public static (string Title, string Description)? Describe(DependencyObject? element)
    {
        (string, string)? fallback = null;
        for (var current = element; current is not null; current = Parent(current))
        {
            if (current is not FrameworkElement view) continue;
            var title = AutomationProperties.GetName(view);
            if (string.IsNullOrWhiteSpace(title)) title = view switch
            {
                HeaderedContentControl { Header: string header } => header.Replace("_", ""),
                HeaderedItemsControl { Header: string header } => header.Replace("_", ""),
                ContentControl { Content: string content } => content.TrimEnd(' ', '✓'),
                _ => ""
            };
            if (GetHint(view) is { } explicitHint) return (title, explicitHint);
            if (view.Tag is string action && ForAction(action) is { } description)
                return (view is MenuItem { InputGestureText.Length: > 0 } menu ? $"{title} · {menu.InputGestureText}" : title, description);
            var label = title.Split(" · ", 2, StringSplitOptions.None)[0];
            if (Controls.TryGetValue(label, out var fieldHint)) return (title, fieldHint);
            if (view is Slider range && title.Length > 0)
                return (title, $"Glisse le curseur ou utilise les flèches. Plage de {range.Minimum:0.##} à {range.Maximum:0.##}." +
                    (view.ToolTip is string sliderTip ? " " + sliderTip + "." : ""));
            if (view.ToolTip is string tip && !string.IsNullOrWhiteSpace(tip) && !string.IsNullOrWhiteSpace(title))
                return (title, tip);
            if (fallback is not null || string.IsNullOrWhiteSpace(title)) continue;
            var usage = view switch
            {
                MenuItem => "Ouvre cette commande du menu actif.",
                ButtonBase => "Clique pour exécuter l’action ou ouvrir ses réglages.",
                ComboBox => "Ouvre la liste pour choisir une option.",
                Slider => "Glisse le curseur ou utilise les flèches lorsque le curseur a le focus.",
                TextBox => "Saisis la valeur dans le champ. Les limites sont indiquées si la saisie est invalide.",
                _ => null
            };
            if (usage is not null) fallback = (title, usage);
        }
        return fallback;
    }

    private static DependencyObject? Parent(DependencyObject current) =>
        (current is Visual or Visual3D ? VisualTreeHelper.GetParent(current) : null) ??
        (current as FrameworkElement)?.Parent ?? (current as FrameworkElement)?.TemplatedParent ??
        (current as FrameworkContentElement)?.Parent ?? LogicalTreeHelper.GetParent(current);
}
