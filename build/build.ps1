[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string] $Configuration = 'Release',
    [switch] $Publish,
    [switch] $NoRestore,
    [string] $Sdk,
    [string] $Output = 'publish/CADRA-0.5.4'
)

$ErrorActionPreference = 'Stop'
$projectRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
Push-Location $projectRoot
try {
    if (!$Sdk) {
        $localSdk = Join-Path $projectRoot '.tools/dotnet/dotnet.exe'
        if (Test-Path -LiteralPath $localSdk) {
            $Sdk = $localSdk
            $env:DOTNET_CLI_HOME = Join-Path $projectRoot '.tools/home'
            $env:NUGET_PACKAGES = Join-Path $projectRoot '.tools/packages'
            $env:NUGET_HTTP_CACHE_PATH = Join-Path $projectRoot '.tools/http'
        } else {
            $Sdk = (Get-Command dotnet -ErrorAction Stop).Source
        }
    }
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = 'true'
    $env:DOTNET_NOLOGO = 'true'
    function Invoke-CadraDotnet {
        & $Sdk @args
        if ($LASTEXITCODE -ne 0) { throw "dotnet a échoué ($LASTEXITCODE) : $args" }
    }
    if (!$NoRestore) {
        Invoke-CadraDotnet restore CADRA.slnx --configfile (Join-Path $projectRoot 'NuGet.Config') '-m:1' '-nr:false'
    }
    Invoke-CadraDotnet build CADRA.slnx -c $Configuration --no-restore '-m:1' '-nr:false' '-p:UseSharedCompilation=false'
    Invoke-CadraDotnet "tests/bin/$Configuration/net10.0-windows/CADRA.Tests.dll" 'artifacts/qa-draw-print'
    if ($Publish) {
        if (!$NoRestore) {
            Invoke-CadraDotnet restore src/App/CADRA.csproj --configfile (Join-Path $projectRoot 'NuGet.Config') -r win-x64 '-p:SelfContained=true' '-m:1' '-nr:false'
        }
        $destination = [IO.Path]::GetFullPath($Output, $projectRoot)
        Invoke-CadraDotnet publish src/App/CADRA.csproj -c $Configuration -r win-x64 --self-contained true --no-restore -o $destination '-m:1' '-nr:false' '-p:UseSharedCompilation=false'
        & (Join-Path $PSScriptRoot 'notices.ps1') -Destination (Join-Path $destination 'Licences') -Sdk $Sdk
        Get-FileHash -Algorithm SHA256 (Join-Path $destination 'CADRA.exe')
    }
} finally {
    Pop-Location
}
