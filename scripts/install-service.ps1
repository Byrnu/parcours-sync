<#
.SYNOPSIS
    Installe ou met à jour le service Windows à partir de la publication locale.

.PARAMETER Path
    Destination de l’exécutable et du dossier de données local.

.PARAMETER Name
    Nom du service dans le gestionnaire de services Windows.

.EXAMPLE
    ./scripts/install-service.ps1 -Name ParcoursSync

.NOTES
    Exige des droits administrateur et la publication Windows. Une installation incomplète échoue.
#>
[CmdletBinding()]
param(
    [string]$Path = 'C:\ParcoursSync',
    [ValidatePattern('^[a-zA-Z0-9][a-zA-Z0-9_.-]{0,79}$')][string]$Name = 'ParcoursSync'
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$principal = [Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent())
if (!$principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw "Exécutez le script en tant qu'administrateur."
}
$source = Join-Path (Split-Path -Parent $PSScriptRoot) 'publish/win-x64/service'
if (!(Test-Path -LiteralPath (Join-Path $source 'parcours-sync-service.exe') -PathType Leaf)) {
    throw 'La publication win-x64 du service est introuvable.'
}
$destination = [IO.Path]::GetFullPath($Path)
$app = Join-Path $destination 'service'
$data = Join-Path $destination 'data'
$existing = Get-Service -Name $Name -ErrorAction SilentlyContinue
if ($existing -and $existing.Status -ne 'Stopped') {
    Stop-Service -Name $Name
}
New-Item -ItemType Directory -Path $app, $data -Force | Out-Null
Get-ChildItem -LiteralPath $source -Force | Copy-Item -Destination $app -Recurse -Force
& icacls.exe $data '/inheritance:r' '/grant:r' '*S-1-5-18:(OI)(CI)F' '*S-1-5-32-544:(OI)(CI)F' '*S-1-5-19:(OI)(CI)M'
if ($LASTEXITCODE -ne 0) { throw 'Impossible de protéger le dossier de données.' }
$executable = Join-Path $app 'parcours-sync-service.exe'
$binPath = '"{0}" --ServiceName={1} --DataPath="{2}"' -f $executable, $Name, $data
$arguments = @{
    PathName = $binPath
    StartMode = 'Automatic'
    StartName = 'NT AUTHORITY\LocalService'
    StartPassword = ''
}
if ($existing) {
    $instance = Get-CimInstance -ClassName Win32_Service -Filter "Name='$Name'"
    $result = Invoke-CimMethod -InputObject $instance -MethodName Change -Arguments $arguments
}
else {
    $arguments.Name = $Name
    $arguments.DisplayName = $Name
    $arguments.ServiceType = [byte]16
    $arguments.ErrorControl = [byte]1
    $arguments.DesktopInteract = $false
    $result = Invoke-CimMethod -ClassName Win32_Service -MethodName Create -Arguments $arguments
}
if ($result.ReturnValue -ne 0) { throw "Impossible de configurer le service Windows (code $($result.ReturnValue))." }
Start-Service -Name $Name
