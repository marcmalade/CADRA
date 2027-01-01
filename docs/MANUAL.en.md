# CADRA User Manual

## Getting started

CADRA is a Windows workspace for building photo sheets, developing images and preparing prints. Corrections, masks and artwork are stored as project settings. You can reuse a source image in several frames with different settings.

1. Extract the portable folder and run `CADRA.exe`. Keep the executable and its accompanying files together.
2. In **Photos**, import images. Use **↶ 90°**, **↷ 90°** or **Découpe…** on the selection. Open **Ajuster** to develop a photo and add its edited version to the library.
3. Use **Composer la sélection** to fill a sheet or **Ajouter en calques** for a freeform layout. In **Composer**, click a shape to edit its position and appearance in **Zone**. Double-click a photo to adjust the placement.
4. Open **Imprimer** to check paper, scale and margins, or **Fichier → Exporter les planches…** to write output files. Save the project with `Ctrl+S` to reopen it later. The menu labels in this guide match the French interface.

## Workspaces, navigation and help

- The workspaces appear in this order. **Photos** is the image library, **Ajuster** is for development, **Composer** contains the sheet and **Imprimer** prepares the print job.
- **Composer** shows the sheet, filmstrip and inspector. Use the wheel to zoom and middle-drag to pan. **Ajuster** below the sheet resets the view. **Aperçu** hides editing guides. **Toutes les pages** shows sheet thumbnails.
- The right pane offers **Page** for the sheet, **Zone** for placements, **Photo** for the library and **Développer** for correction controls. Drag the dividers to resize the inspector and filmstrip. **Affichage → Espaces de travail…** saves and recalls workspace layouts.
- Use the **?** button at the bottom to enable contextual help. Hover a command, setting or menu to read about it in the status area. The **Aide** menu includes both manuals, quick start, shortcuts and diagnostics. `F1` opens the manual. Switch languages, select a chapter or search by keyword inside the reader.

## Files, projects and the photo library

- **Fichier → Importer photos…** (`Ctrl+I`) accepts multiple files. Folder import includes subfolders. You can drop files onto CADRA. JPEG, PNG, TIFF, BMP and WebP are supported. HEIF and RAW depend on the Windows codecs installed.
- Filter the library by name, camera, lens, original or cutout, and favorites. Sort by project order, name, date, dimensions or unplaced status. Use `Ctrl+click` or `Shift+click` to select multiple thumbnails. The Photos menu can rename, set repeat count, favorite, duplicate, rotate by 90° and change the project order.
- **Enregistrer** saves a `.cadra` project linked to source photos unless those assets are embedded. **Enregistrer une copie portable…** embeds the photos and LUTs used in the project. Use that copy on another PC. **Enregistrer une copie…** writes a copy and keeps the current project open at its existing path.
- If a source moves, use **Fichier → Relocaliser les photos…**. CADRA can offer a recovery snapshot after interruption. Set the recovery interval in **Préférences**. Layout edits, masks and image adjustments are applied to the open project as you work. Use **Enregistrer** to write them to disk.

## Sheets, frames, grids and pagination

- **Page → Format, marges et repères…** sets paper, orientation, margins, gutters, background, safety, bleed, overlap and marks. Set the printable area or read it from the driver. Cut marks follow the frames.
- **Grille…** offers rows and columns, exact physical sizes, smart distribution, equal widths or heights, uniform long or short edges, and free layout. Set a frame ratio when dimensions need to share specific proportions. Check capacity before paginating.
- Choose a **Modèle** or add a free zone with **Ajouter une zone libre…**. **Subdiviser…** divides a zone into rows and columns. **Fusionner** combines contiguous zones and keeps the first placed photo when several are present. Save the result as a template to reuse its layout and frames.
- **Paginer** follows the project mode. **Auto** distributes the photos. **Manuelle** keeps manual placement. **Hybride** fills available slots around manual and protected placements. Check repeat counts and library order first. The page navigation controls and **⋯** menu let you move, duplicate, reorder and delete sheets.
- Drop a photo onto a zone to fill it. On a multi-photo drop, the first targets the zone and the remaining images use free slots. **Composer la sélection** fills the current page and continues on additional sheets as needed. **Ajouter en calques** creates floating layers from the selection. Hold **Shift** while dropping from the filmstrip to add a layer on top.

## Placement, transforms and groups

- Click a shape to select it. `Ctrl+click` adds or removes a zone or group. **Calques…** lets you select covered layers as well. Drag the content to move it or the lower-right handle to resize it. Hold `Alt` before dragging to move the photo within its frame. Hold `Shift` before dragging on the sheet to exchange two photos.
- The **Zone** pane shows X, Y, width, height, rotation, opacity, blend mode and edge treatment. Valid changes apply automatically to every editable item in the selection and stay in place when you select another shape. Press `Enter` for immediate validation. An invalid value displays a message and the last valid setting remains applied. Locked zones are preserved.
- **mm / px** uses sheet pixels at the default printing DPI. At 300 DPI, 300 px equals 25.4 mm. The arrow keys nudge an active pixel field one pixel at a time. X and Y move the selection together. Width and height scale its overall bounds. Enable **Même taille par calque** to size each layer separately and **Conserver les proportions** to keep both axes proportional.
- **Rotation** in the Zone pane rotates the entire layer. Use **↶ 90°** or **↷ 90°** in **Ajuster** to turn the photo inside its frame. The frame clips the visible result and the image remains available in full. Use **Zone → Image dans le cadre** to reposition or zoom, or select **Ajuster** there to fit the whole photo. **Placement de la photo…** includes content rotation and a manual crop rectangle.
- **Cadre et masque avancés…** sets mat, photo window, border, corner radius, aspect and caption. A simple SVG path can act as a frame. Enable **Afficher le cadre** to show the frame background or border around a cutout. The background and stroke accept hex colors and palette swatches.
- Select at least two shapes and choose **Grouper**. Clicking a member selects its group. The **Composition** menu, right-click menu and **Zone** pane show **Dégrouper** whenever a group member is selected. This releases the entire group and preserves its placements. **Aligner et distribuer…** aligns or spaces the selection.

## Layering, edges and snapping

- **Superposition** allows overlap. In **Calques…**, the top entry is foremost. Use the order controls in **Zone** to raise, lower, bring to front or send to back. Lock a zone before editing nearby layers.
- **Net** keeps the original sharp edge. **Fondu doux** feathers it. **Spray** scatters transparency along the perimeter. Set the transition width in mm or sheet pixels. Place another layer beneath an edge to see the overlap blend. Opacity and blending modes such as Multiply, Screen, Overlay and Difference control how layers mix.
- **Aimants…** controls contour snapping, X/Y edge and center alignment, grid snapping and the reach in screen pixels. Cyan marks the reference and green marks the moving edge. Hold `Alt` after starting a drag to suspend snapping for that gesture.
- Press `A` or click **Arêtes**, choose two edges and click **Coller ces deux arêtes…**. The first edge is zone 1. **Aimants… → Sens du raccord** chooses which layer moves. The inspector shows coordinates, angle, length and Z order. Straight edges can meet at their centers, endpoints or clicked points. Curves use the tangent at the clicked point. A positive gap adds space, zero joins, and a negative gap overlaps. `Escape` exits inspection.

## Cropping, masks and cutout variants

1. Open **Découpe…** from Photos or Adjust. **Auto · marges** looks for borders and uniform margins. **Auto · capture d’écran** allows wider interface bars. Check the preview and refine with the handles if needed. The Photos menu can auto-crop multiple images.
2. Use **Recadrer** to draw or move the rectangle and adjust its eight handles. Choose a ratio such as 1:1, 4:5, 3:2 or 16:9. Percentage fields provide exact entry. **Image entière** restores the full crop area.
3. In **Masques**, add a rectangle, square, circle, ellipse, star, cloud, grains, hexagon, heart, diamond or free path. Move, resize and rotate it. Set detail or roundness as available. Combine shapes by addition, subtraction or intersection and reorder them to change the result.
4. **Ajouter en fin de bibliothèque** appends and selects a separate variant. **Modifier la découpe existante** updates the current cutout. **Créer une découpe par masque** separates additive shapes. Areas outside the masks are transparent. Use **Découpes** to find variants again.

## Mathematical pattern generator

- Select a starter shape and open **Générer un motif…**. Choose strips, a mosaic, nested shapes, a spiral or a rosette. Examples and **Insérer…** provide editable formula parts. Inspect the live result before placing it.
- `i` starts at 1, `n` is the number of elements and `t` runs from 0 to 1. Combine `+ - * / % ^` and parentheses. Use a decimal point. Constants are `pi`, `tau`, `phi`, `e`, `silver` and `goldenangle`. **Aide formules** lists `fib`, `lucas`, `sqrt`, `cbrt`, `pow`, `exp`, `log`, `log2`, `sin`, `cos`, `tan`, `sind`, `cosd`, `atan`, `triangle`, `abs`, `sign`, `floor`, `ceil`, `round`, `fract`, `min`, `max`, `hypot`, `mod`, `clamp` and `mix`.
- Try `fib(i)+mod(i,3)` for alternating strip widths, `1+.4*cos(t*tau)` for varying sizes, `fract(i*phi)` to reorder mosaic tiles, or `i*goldenangle` for spiral angles. The order formula sorts pieces or sets an angle, depending on geometry. Mosaics also accept a column-width formula.
- **Mesures de référence** sets print width, gutter and step. Six Fibonacci strips with a 3 mm step measure 3, 3, 6, 9, 15 and 24 mm at the reference placement width and 100% print scale.
- **Appliquer le motif** keeps the layout as one cutout. **Créer les morceaux** adds individual pieces to the library. **Enregistrer** saves the starter shape and editable formulas. Exchange recipes as `.cadrapattern` files. Favorites move to the top of the list. A pattern can contain up to 48 elements.

## Image development and comparison

- Double-click a photo to open **Ajuster**. When opened from **Photos**, **Nouvelle version · bibliothèque** adds a version on the first adjustment. Further edits update that entry. Choose **Cette occurrence** to edit a placement or **Source partagée** to update all uses of the source. More specific values take precedence in the order document, group, source, occurrence.
- The side pane starts with common **Lumière**, **Couleur** and **Détail** controls. Select **Réglages avancés** for all sliders. Type exact numeric values or double-click a slider to reset it to neutral. **Dessin…** is on the toolbar. Open **Plus…** for curves, film simulations and presets.
- **AUTO NATURAL** proposes editable corrections. **Plus… → AUTO…** offers other looks, intensity and white balance options. Batch automation analyzes each source separately and leaves its results editable.
- Use **Côte à côte** for side-by-side comparison, **Séparateur** for the split line, or hold **Original**. Drag the split line or use its arrow keys. **Inverser les côtés** swaps the views.

## LUTs, film simulations, presets and proofing

- **LUTs…** loads the curated catalog and personal folder when available. Import a supported 1D or 3D `.cube`, `.3dl`, PNG HaldCLUT or ZIP. Choose a category or favorite, set intensity and decide whether to apply a LUT before or after correction. A technical camera LUT expects its declared input color space.
- The curated catalog is supplied separately beside the app. Use **Lancer CADRA avec les LUTs.cmd** or set `CADRA_LUT_ROOT` to another library. LUTs used by a project are embedded when saved.
- **Argentique…** offers color, monochrome, instant and optical simulations. Adjust intensity. **Presets…** recalls settings and imports or exports `.cadrapreset` files. **Copier / Coller le développement** transfers chosen settings between photos or placements. A variant stores a named state in the project.
- **Profil ICC d’épreuve…** simulates a paper/profile response on screen. The Windows display profile can be enabled separately. For image exports, an RGB profile can convert the pixels and be embedded in the file.

## Creative effects and artwork

- **Effets…** lists common effects first, including negative, hue shift and tone maps. It also includes gradient, posterization, halftone, pearlescent, iridescent, holographic diamond, glitter and prism. The fields follow the selected effect. Edit hex colors for tone maps. A gradient color in `#AARRGGBB` sets alpha as well.
- **Dessin…** offers brushes, markers, pencil, pastel, dry brush, spray, stamp and clone. Set size, opacity, tip and palette. Spot colors and materials are simulated in RGB.
- `Alt+click` sets the clone source. A rectangular selection limits fill and following actions. The eraser clears annotation to reveal the photo. Drag between two points for a gradient. Enter text and click to place it. Undo individual strokes in the editor, then choose **Appliquer le dessin** to keep the recipe at the active scope.
- The workshop shows the crop and mask of a cutout. For a mosaic, draw on its source image. Strokes follow the tiles that reuse those parts of the photo. For a locked placement, **Ajouter le dessin à la bibliothèque** creates an edited version from the source photo in the library.

## Printing, media and calibration

1. Open **Imprimer** (`Ctrl+P`) and **Imprimante et papier…**. Select the Windows printer, paper, media, quality, color and duplex from those advertised by the driver. Choose **Pivoter à 90° · papier portrait** to rotate landscape pages for printing on portrait paper while keeping the saved layout.
2. Choose **Taille réelle (100 %)** to retain measurements, **Ajuster à la zone imprimable** to fit the sheet, or **Réduire si nécessaire** to preserve actual size whenever possible. Check centering, clipping, missing files and effective resolution warnings.
3. Use **Toutes les pages** to review each sheet. **1:1** shows estimated physical size from Windows DPI and calibration. Double-click a photo to edit it. **Retour à l’impression** refreshes the print preview.
4. In **Imprimer les pages…**, use ranges such as `1,3-5`. **Impaires** and **Paires** split a manual duplex run into odd and even pages. Confirm the feeding direction for your printer. CADRA asks before submitting the pages.

**Calibrer…** generates a PDF calibration target for the active paper. Print at 100%, measure the marks and enter any offset. CADRA remembers the correction per printer queue and paper size. Use the measured driver printable area when available. A4 and US 4 × 6 inch paper have different physical dimensions.

## Exporting and sharing

- **Fichier → Exporter les planches…** writes a multipage PDF or PNG, JPEG and TIFF images. Choose pages, DPI, background and marks. Multiple images are numbered in a folder. JPEG has a quality control. Image output can use an RGB ICC profile.
- Exports retain layout, masks, corrections and artwork. Supported frames and cut marks remain vector paths in PDF. Feathered and sprayed layers are embedded as transparent images. Select 100% in your PDF reader to preserve physical measures at print time.
- Save a **copie portable** `.cadra` to continue editing on another computer. Export a layout template, `.cadrapattern` recipe or `.cadrapreset` instead when you want to share just the reusable settings.

## Extensions, external editor and preferences

- **Extensions** manages `.cadra-plugin.json` filter manifests, activation and diagnostics. The `.NET CADRA v1` interface works on a copy and imports a checked result. The G’MIC adapter uses a local executable you provide. External extensions run under your Windows account permissions.
- **Éditeur externe…** opens a working PNG. **Réimporter la version externe** adds a separate photo. **Importer un preset XMP…** translates a supported subset of Camera Raw settings and reports the entries it imported or skipped.
- **Édition → Préférences…** controls interface scaling, initial folder, recent files, reopening, recovery, history depth, screen calibration, print DPI, grid step and edge-join direction. **Affichage → Espaces de travail…** manages named workspace layouts.

## Keyboard and mouse shortcuts

- `Ctrl+N` new project, `Ctrl+O` open, `Ctrl+I` import, `Ctrl+S` save, `Ctrl+Shift+S` save as, `Ctrl+P` prepare printing.
- `Ctrl+Z` undo, `Ctrl+Y` or `Ctrl+Shift+Z` redo, `Ctrl+A` select all, `Ctrl+D` duplicate, `Ctrl+C` copy, `Ctrl+V` paste, `Ctrl+X` cut a zone, `Delete` remove a photo or item according to the workspace.
- `A` inspect edges in Compose, `Escape` leave the tool or deselect, `F1` open the manual, `F11` full screen, `Page Up / Page Down` navigate.
- Wheel zooms and middle-drag pans. `Ctrl+click` extends sheet selection. Arrow keys adjust Zone fields and move the comparison handle while it has focus.

## Troubleshooting

- **A source is missing.** Relink it or use a portable project when moving work to another PC. Check that Windows can decode the image format.
- **A field rejects a value.** Check the sheet bounds, overlap permission, frame dimensions and zone lock. Pixel inputs require integers. The last valid values remain in use.
- **The other layer moves during an edge join.** Check the direction in Aimants. The first clicked edge defines zone 1. The Mobile and Reference labels and colors show the roles before the join.
- **The print is smaller or clipped.** Compare actual size with the printable area and check the driver settings. Print and measure a calibration target to distinguish driver scaling from CADRA placement.
- **A LUT catalog is missing.** Check the local root or use the launcher with the curated catalog beside the app. A technical LUT can give unexpected results when used in the wrong input space.
- **A render or extension fails.** Use **Aide → Diagnostic et journal…** to see the version, local profile, active printer and recent errors. If an extension fails, disable it and continue with the project settings.
