[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Destination,
    [string] $Sdk = 'dotnet'
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$cache = $env:NUGET_PACKAGES
if (!$cache) {
    $answer = & $Sdk nuget locals global-packages --list
    if ($LASTEXITCODE -ne 0) { throw 'Cache NuGet introuvable.' }
    $cache = ($answer -split ': ', 2)[1].Trim()
}
New-Item -ItemType Directory -Force -Path $Destination | Out-Null
$managed = @{
    'CommunityToolkit.Mvvm-LICENSE.md' = 'communitytoolkit.mvvm/8.4.2/License.md'
    'SkiaSharp-LICENSE.txt' = 'skiasharp/4.156.0/LICENSE.txt'
    'SkiaSharp-Win32-THIRD-PARTY-NOTICES.txt' = 'skiasharp.nativeassets.win32/4.156.0/THIRD-PARTY-NOTICES.txt'
}
foreach ($name in $managed.Keys) {
    Copy-Item -LiteralPath (Join-Path $cache $managed[$name]) -Destination (Join-Path $Destination $name)
}
$deps = Get-Content -Raw (Join-Path (Split-Path -Parent $Destination) "CADRA.deps.json") | ConvertFrom-Json
foreach ($name in @('microsoft.netcore.app.runtime.win-x64', 'microsoft.windowsdesktop.app.runtime.win-x64')) {
    $runtime = $deps.libraries.PSObject.Properties.Name | Where-Object { $_ -like "runtimepack.$name/*" } | Select-Object -First 1
    if (!$runtime) { throw "Le runtime $name est absent de la publication." }
    $version = $runtime.Split('/')[-1]
    $assets = Get-Item -LiteralPath (Join-Path $cache "$name/$version")
    foreach ($notice in (Get-ChildItem -LiteralPath $assets.FullName -File | Where-Object { $_.Name -match 'LICENSE|NOTICE' })) {
        Copy-Item -LiteralPath $notice.FullName -Destination (Join-Path $Destination ($name + '-' + $notice.Name))
    }
}
Copy-Item -LiteralPath (Join-Path $root 'docs/LICENCES.md') -Destination $Destination
Get-ChildItem -LiteralPath (Join-Path $root 'docs/notices') -File | ForEach-Object {
    Copy-Item -LiteralPath $_.FullName -Destination $Destination
}
