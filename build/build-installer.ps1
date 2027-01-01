[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $MakeNsis,
    [string] $PublishDirectory = 'publish/CADRA-0.5.4',
    [string] $Output
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$publish = (Resolve-Path -LiteralPath ([IO.Path]::GetFullPath($PublishDirectory, $root))).Path
foreach ($file in @('CADRA.exe', 'CADRA.dll', 'coreclr.dll', 'PresentationFramework.dll', 'Licences/LICENCES.md')) {
    if (!(Test-Path -LiteralPath (Join-Path $publish $file) -PathType Leaf)) {
        throw "Fichier absent de la publication autonome : $file"
    }
}

$version = (Get-Item -LiteralPath (Join-Path $publish 'CADRA.exe')).VersionInfo.ProductVersion -replace '\+.*$'
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw "Version de publication non prise en charge : $version" }
if (!$Output) { $Output = "publish/CADRA-$version-Setup-win-x64.exe" }
$destination = [IO.Path]::GetFullPath($Output, $root)
$relativeOutput = [IO.Path]::GetRelativePath($publish, $destination)
if (![IO.Path]::IsPathRooted($relativeOutput) -and $relativeOutput -notmatch '^\.\.(\\|/|$)') {
    throw "Placez l’installateur en dehors du dossier de publication autonome."
}

$manifest = [IO.Path]::GetTempFileName()
try {
    $files = Get-ChildItem -LiteralPath $publish -Force -Recurse -File
    $directories = Get-ChildItem -LiteralPath $publish -Force -Recurse -Directory | Sort-Object FullName -Descending
    & {
        foreach ($file in $files) {
            $path = [IO.Path]::GetRelativePath($publish, $file.FullName).Replace('$', '$$')
            '  Delete "$INSTDIR\' + $path + '"'
        }
        foreach ($directory in $directories) {
            $path = [IO.Path]::GetRelativePath($publish, $directory.FullName).Replace('$', '$$')
            '  RMDir "$INSTDIR\' + $path + '"'
        }
    } | Set-Content -LiteralPath $manifest -Encoding utf8BOM

    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $destination) | Out-Null
    & $MakeNsis /WX /INPUTCHARSET UTF8 "/DCADRA_VERSION=$version" "/DCADRA_PUBLISH=$publish" "/DCADRA_SETUP=$destination" `
        "/DCADRA_ICON=$(Join-Path $root 'src/App/Assets/Cadra.ico')" "/DCADRA_UNINSTALL_FILES=$manifest" `
        (Join-Path $PSScriptRoot 'CADRA.nsi')
    if ($LASTEXITCODE -ne 0) { throw "La compilation de l’installateur a échoué ($LASTEXITCODE)." }
    Get-FileHash -LiteralPath $destination
} finally {
    Remove-Item -LiteralPath $manifest
}
