# Limites connues de CADRA 0.1

- HEIC/HEIF et RAW dépendent du codec Windows installé et du modèle de fichier. La phase 1 exploite l’image que fournit Windows. Un pipeline RAW avec dématriçage et traitement haute précision relève du laboratoire photo. Les TIFF 16 bits sont décodés et les originaux conservés. L’aperçu et le PNG de cette version sont en 8 bits.
- Le masque SVG prend en charge un seul tracé avec un `viewBox` optionnel. Les transformations, groupes, styles et documents multipaths nécessitent un importateur SVG plus complet.
- Les marges de composition, les guides et la géométrie imprimable sont stockés par page. Le pilote actif est interrogé au moment de l’envoi. L’impression de phase 1 cible la page active, avec le dialogue Windows, au format exact et à 300 DPI.
- Les profils ICC sont relevés à l’import lorsque les métadonnées ou WIC les exposent. Les conversions d’épreuve écran, les profils papier et la calibration de l’imprimante appartiennent aux phases suivantes.
- Le catalogue local de LUTs a été établi à partir de mesures sur des sondes RGB. L’espace d’entrée doit être vérifié pour chaque fichier dont le producteur ne l’indique pas. Les LUTs restent dans le dossier local et hors de l’exécutable.
- La publication est un dossier autonome Windows x64. `CADRA.exe` s’ouvre directement depuis ce dossier. La version est destinée aux tests locaux et ne porte pas de signature de distribution.
