<p align="center">
  <img src="src/App/Assets/logo.png" width="270" alt="Seventh Moon Labs">
</p>

<h1 align="center">CADRA · Photo Layout and Printing</h1>

**English** · [Français](README.fr.md) · [User manual](docs/MANUAL.en.md) · [Release notes](https://github.com/marcmalade/CADRA/releases/tag/v0.5.4) · [SHA-256](https://github.com/marcmalade/CADRA/releases/download/v0.5.4/CADRA-0.5.4-Setup-win-x64.exe.sha256)

CADRA lets you develop photos, arrange them on sheets at precise physical dimensions, and check the result against your printer’s margins. Use one image in several frames, give each placement its own crop and adjustments, then print the sheets or export a multipage PDF.

<p align="center">
  <a href="https://github.com/marcmalade/CADRA/releases/download/v0.5.4/CADRA-0.5.4-Setup-win-x64.exe"><img src="docs/media/download.svg" width="396" alt="Download CADRA 0.5.4 for Windows x64"></a>
</p>

## Screenshots

<table>
  <tr>
    <td align="center" width="50%"><strong>Photos · Image library</strong><br>
      <a href="docs/media/photos.png"><img src="docs/media/photos.png" width="100%" alt="Five cutouts in the photo library"></a></td>
    <td align="center" width="50%"><strong>Ajuster · Photo development</strong><br>
      <a href="docs/media/adjust.png"><img src="docs/media/adjust.png" width="100%" alt="Tonal adjustments and histogram for a triangular cutout"></a></td>
  </tr>
  <tr>
    <td align="center" width="50%"><strong>Composer · Sheet layout</strong><br>
      <a href="docs/media/compose.png"><img src="docs/media/compose.png" width="100%" alt="Overlapping masked layers on an A4 sheet with a filmstrip"></a></td>
    <td align="center" width="50%"><strong>Imprimer · Print preview</strong><br>
      <a href="docs/media/print.png"><img src="docs/media/print.png" width="100%" alt="A4 print preview with paper boundaries and scale controls"></a></td>
  </tr>
</table>

## Install and run

Download the [Windows 11 x64 installer](https://github.com/marcmalade/CADRA/releases/download/v0.5.4/CADRA-0.5.4-Setup-win-x64.exe), run it under your Windows account and open **CADRA** from the Start menu. The installer includes .NET and WPF.

The interface is in French. Press `F1` and choose English in the manual reader, or open the [English](docs/MANUAL.en.md) or [French](docs/MANUEL.fr.md) manual here. Use **?** in the status bar for help with the command under the pointer.

## Explore CADRA

1. **Photos** — Press `Ctrl+I` to import images. Use **Non placées** to find photos that still need a place on a sheet. **Découpe…** lets you trim borders, combine masks or generate a pattern.
2. **Ajuster** — Double-click a photo to adjust exposure and color, compare versions, apply a LUT or draw over the image. Edits stay in the project and the original file stays intact.
3. **Composer** — Choose **Composer la sélection** to fill as many sheets as needed. For a freeform layout, choose **Ajouter en calques**, then arrange layers and adjust each frame in **Zone**.
4. **Imprimer** — Press `Ctrl+P` to check scale and printable margins. Rotate a landscape sheet on portrait paper for printing, or choose **Fichier → Exporter les planches…** for PDF or image files.

Save with `Ctrl+S` to keep a linked `.cadra` project. Choose **Enregistrer une copie portable…** to take the photos and LUTs to another computer.

## Build from source

Run this command from the repository root on Windows x64 with PowerShell 7 and the .NET 10 x64 SDK.

```powershell
.\build\build.ps1 -Publish
```

The script restores dependencies, builds the Release configuration, runs the test suite and writes the self-contained app to `publish/CADRA-0.5.4/`. Keep the files together and launch `CADRA.exe`. The tests generate sample projects and exports under `artifacts/qa-draw-print/`.

To package the app, point the installer script at NSIS 3.13.

```powershell
.\build\build-installer.ps1 -MakeNsis 'C:\Tools\NSIS\makensis.exe'
```

The installer is written to `publish/CADRA-0.5.4-Setup-win-x64.exe`.

[Architecture](ARCHITECTURE.md) · [Test report](TEST_REPORT.md) · [Known limitations](KNOWN_LIMITATIONS.md) · [Third-party notices](docs/LICENCES.md)
