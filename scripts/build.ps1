<#
.SYNOPSIS
    Compile, teste et publie la CLI et le service avec le SDK .NET.

.DESCRIPTION
    Utilise le SDK .NET pour compiler avec les avertissements traités comme des erreurs et publier
    les deux exécutables en mode autonome.

.PARAMETER Runtime
    Identifiant de plateforme publié, par exemple win-x64 ou linux-arm64.

.PARAMETER SkipTests
    Publie sans lancer les tests du dépôt.

.EXAMPLE
    ./scripts/build.ps1 -Runtime win-x64

.NOTES
    Prérequis : SDK .NET de la solution. Un échec interrompt la publication.
#>
[CmdletBinding()]
param(
    [ValidateSet('win-x64', 'linux-x64', 'linux-arm64')][string]$Runtime = 'win-x64',
    [switch]$SkipTests
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location -LiteralPath $root
try {
    $sdk = & dotnet --version
    if ($LASTEXITCODE -ne 0 -or $sdk -notmatch '^10\.') { throw 'Le SDK .NET 10 est requis.' }
    Write-Host "SDK .NET $sdk"
    & dotnet build ParcoursSync.slnx -c Release -warnaserror --nologo
    if ($LASTEXITCODE -ne 0) { throw 'La compilation a échoué.' }
    if (!$SkipTests) {
        & dotnet test ParcoursSync.slnx -c Release --no-build --nologo
        if ($LASTEXITCODE -ne 0) { throw 'Les tests ont échoué.' }
    }
    $extension = if ($Runtime.StartsWith('win-')) { '.exe' } else { '' }
    foreach ($output in @(
        @{ Project = 'ParcoursSync.Cli'; Folder = 'cli'; Name = 'parcours-sync' },
        @{ Project = 'ParcoursSync.Service'; Folder = 'service'; Name = 'parcours-sync-service' }
    )) {
        $folder = Join-Path $root "publish/$Runtime/$($output.Folder)"
        $publishArgs = @("src/$($output.Project)", '-c', 'Release', '-r', $Runtime, '--self-contained', 'true',
            '-p:PublishSingleFile=true', '-p:IncludeNativeLibrariesForSelfExtract=true', '-p:DebugType=None', '-o', $folder, '--nologo')
        & dotnet publish @publishArgs
        if ($LASTEXITCODE -ne 0) { throw 'La publication a échoué.' }
        $source = Join-Path $folder ($output.Project + $extension)
        $target = Join-Path $folder ($output.Name + $extension)
        Move-Item -LiteralPath $source -Destination $target -Force
    }
}
finally {
    Pop-Location
}
