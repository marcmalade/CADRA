# Dépendances et licences — CADRA 0.3

| Composant | Version | Licence et usage |
| --- | --- | --- |
| .NET Desktop / WPF | 10.0.15, SDK 10.0.404 | Code source MIT et distribution Windows sous .NET Library License. Les notices des paquets d’exécution accompagnent la publication autonome. [Informations de licence .NET](https://github.com/dotnet/core/blob/main/license-information.md) |
| CommunityToolkit.Mvvm | 8.4.2 | MIT. Commandes et notifications du modèle de vue. [Paquet officiel](https://www.nuget.org/packages/CommunityToolkit.Mvvm/8.4.2) |
| SkiaSharp et assets Windows | 4.156.0 | MIT pour les bindings. Skia et composants natifs selon leurs notices incluses dans le paquet. [Projet SkiaSharp](https://github.com/mono/SkiaSharp) |
| MetadataExtractor | 2.9.3 | Apache-2.0. Lecture de métadonnées photographiques. [Dépôt officiel](https://github.com/drewnoakes/metadata-extractor-dotnet) |
| XmpCore | 6.1.10.1 | BSD indiquée par le projet du port .NET. Dépendance transitive de MetadataExtractor. [Dépôt et licence](https://github.com/drewnoakes/xmp-core-dotnet#license) |

Les textes de licence et avis des dépendances accompagnent la publication sous `publish/phase3-win-x64/Licences`. Les codecs et services d’impression sont fournis par Windows. SkiaSharp crée les PDF. WPF et WIC assurent l’encodage des images et l’envoi des pages au pilote.

Le logo de Seventh Moon Labs est le fichier fourni par l’utilisateur. Le code, les photos, les ressources et les LUTs de LAYR et de la bibliothèque personnelle n’entrent pas dans la distribution CADRA. Les LUTs de `others` portent les droits de leurs fournisseurs. Les copies de travail restent dans le répertoire local partagé.
