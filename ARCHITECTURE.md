# Architecture CADRA

## Exécution

`src/Core` contient le modèle immuable, les contraintes en millimètres, la bibliothèque intégrée, la pagination et la sérialisation. Le modèle distingue la source photographique, la zone géométrique et l’occurrence d’une source dans une zone. La pagination utilise l’ordre de la bibliothèque et les répétitions. Le mode hybride réserve les occurrences présentes et les zones protégées.

`src/App` est l’application WPF. Le modèle de vue `Workspace` s’appuie sur CommunityToolkit.Mvvm pour les changements d’état et les commandes d’historique. Les vues WPF portent les dialogues, les interactions de souris et l’intégration Windows. Le rendu SkiaSharp CPU est partagé entre l’aperçu et les sorties. Les guides, la sélection et les masques de zone imprimable sont ajoutés à l’aperçu. Le PNG et l’impression à 100 % utilisent le contenu composé à la résolution de sortie.

Les importations inspectent les sources en arrière-plan, avec validation réelle du décodage. Les miniatures et le canevas utilisent des tailles de décodage et caches séparés. Une édition de placement ou un geste produit un instantané documentaire annulable. Les changements de zoom ou de panneaux concernent la vue et se conservent dans les préférences.

## Modèles de géométrie

Une page définit son papier, ses marges, ses gouttières, sa zone imprimable, sa sécurité et son fond perdu. Une subdivision possède des enfants dimensionnés par poids ou par longueur imposée. Les zones libres positionnent un rectangle dans la zone utile, avec des dimensions physiques optionnelles. Un déplacement hors d’une subdivision laisse une zone d’espacement qui conserve les proportions de l’arbre. Les grilles exactes conservent la taille imposée lorsqu’elles sont redistribuées. Les masques et marges internes définissent les dimensions du cadre et de la fenêtre photo.

## Format .cadra, version 1

Le projet est une archive ZIP. `project.json` contient `version`, `project` et `assets`. Les photos et pages ont des identifiants UUID. Chaque page sérialise ses paramètres, son arbre, ses zones flottantes et un dictionnaire des placements indexé par l’identifiant de zone. Les distances sont en millimètres, les angles en degrés et les positions relatives sont des fractions de la zone utile. Le cadrage conserve le rapport de la source.

Une source liée enregistre son chemin relatif à l’archive lorsque le volume le permet. Une source incorporée conserve ses octets dans `assets/`, avec longueur et SHA-256 vérifiés à la lecture. L’extraction écrit dans le cache applicatif sous un nom de contenu, sans extraire de chemin fourni par l’archive. L’écriture crée un fichier temporaire voisin, le synchronise, puis remplace le fichier cible. Le répertoire de données par défaut est `%LOCALAPPDATA%\Seventh Moon Labs\CADRA`. `CADRA_DATA` permet d’isoler un profil de test.

Le journal d’annulation est propre à la session. Les sauvegardes de récupération et leurs versions précédentes sont conservées jusqu’à l’enregistrement ou à la fermeture validée. Les modèles personnels sont des fichiers JSON de géométrie et métadonnées sans placement photo.

## Reprise de LAYR

Les documents `DOCUMENT_SCHEMA.md` et `LAYOUT_ENGINE.md` de LAYR et les modules `CanvasStore.kt`, `CanvasController.kt` et `WorkspaceUi.kt` ont guidé le portage des principes suivants : stockage portable et contrôles d’intégrité, sauvegarde atomique avec version précédente, une entrée d’historique par geste, aperçu et sortie avec le même moteur, et inspecteur monochrome contextuel. Le code Kotlin/Compose, le stockage par URI Android, le rendu GLES et les éléments caméra restent dans LAYR. CADRA emploie des unités physiques et les services Windows.

Le logo canonique de Seventh Moon Labs est fourni dans À propos et crédits. L’icône CADRA est un pictogramme de cadre distinct.

## Extension du format et du moteur en phase 2

Le manifeste version 2 ajoute les réglages de développement, leurs révisions et variantes, ainsi que les ressources LUT. Chaque LUT référencée est intégrée sous `luts/<sha256>.<extension>`. Les tables sont vérifiées au chargement. Le lecteur accepte aussi la version 1.

`src/Core/Development.cs` décrit les paramètres et la résolution de portée. Le code de traitement dans `src/App/Lab` sépare le décodage colorimétrique, l’analyse, le moteur float32, les opérations spatiales, les parseurs LUT et les adaptateurs. La composition et le PNG utilisent la même recette calculée. Les modifications transitoires sont annulables par geste. Les rendus d’aperçu périmés sont annulés et le cache est borné. L’épreuve ICC concerne le laboratoire. [Chaîne de développement](docs/DEVELOPPEMENT.md)

## Sorties et format version 3

Le format v3 ajoute l’effet créatif et les annotations normalisées de chaque recette. Le lecteur accepte v1 et v2. Les paramètres du document, du groupe, de la source et de l’occurrence utilisent la même résolution de portée. La gomme et le tampon de clonage modifient la recette d’annotation. Le clonage échantillonne la photo développée.

`PageRenderer` compose en millimètres. Les sorties PNG, JPEG et TIFF partagent le rendu raster et le PDF fournit un canevas vectoriel en points. Le plan d’impression transforme les millimètres du document en millimètres du support déclaré, recalcule l’échelle, et applique la zone imprimable et le profil géométrique. L’aperçu et l’impression résolvent les mêmes recettes. Le tirage fixe les paramètres et le projet avant de produire les pages destinées à Windows. [Impression et export](docs/IMPRESSION.md)
