# Limites connues de CADRA 0.2

- HEIC/HEIF et RAW dépendent du codec Windows et du modèle de fichier. Le développement utilise les données décodées disponibles. Les TIFF 16 bits conservent leur précision dans la chaîne de développement. Le PNG de planche et l’impression de page active restent en 8 bits.
- Les corrections optiques de phase 2 sont manuelles. Les simulations argentiques sont des interprétations originales. AUTO est statistique et mesure les couleurs et les tons de l’image. Le contrôle visuel a couvert quatre références.
- Le masque SVG de cadre prend en charge un seul tracé et un `viewBox` optionnel. Les masques de développement sont radiaux, linéaires ou fondés sur la luminance.
- Les LUTs utilisent les valeurs sRGB encodées et le domaine déclaré. Une LUT technique conçue pour un signal caméra exige la préparation adaptée à son espace d’entrée. CLF et OpenColorIO ne sont pas intégrés. La continuité des axes d’un HaldCLUT est vérifiée selon des critères structurels.
- Les profils écran et l’épreuve ICC concernent la vue Ajuster. Le chemin RVB a été vérifié. La prise en charge d’un profil CMJN dépend de WIC. L’épreuve matérielle, le gamut et la calibration du support restent à vérifier.
- Les extensions d’image .NET utilisent l’API CADRA v1. OpenFX a été étudié. L’adaptateur G’MIC CLI nécessite le programme externe, absent du banc de test. L’import XMP couvre un sous-ensemble de réglages.
- L’impression disponible vise la page active, avec le dialogue Windows et une géométrie à taille réelle. La préparation avancée et les exports multipages sont au périmètre de la phase 3.
- La publication est un dossier Windows x64 autonome destiné à un usage local. L’exécutable et ses dépendances doivent rester ensemble.
