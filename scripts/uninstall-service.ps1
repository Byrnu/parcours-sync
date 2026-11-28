<#
.SYNOPSIS
    Retire le service Windows et conserve la publication et les données locales.

.PARAMETER Name
    Nom du service à retirer du gestionnaire de services Windows.

.EXAMPLE
    ./scripts/uninstall-service.ps1 -Name ParcoursSync

.NOTES
    Exige des droits administrateur. Les fichiers publiés restent disponibles pour une réinstallation.
#>
[CmdletBinding()]
param([ValidatePattern('^[a-zA-Z0-9][a-zA-Z0-9_.-]{0,79}$')][string]$Name = 'ParcoursSync')
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$principal = [Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent())
if (!$principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw "Exécutez le script en tant qu'administrateur."
}
$service = Get-Service -Name $Name -ErrorAction SilentlyContinue
if (!$service) { return }
if ($service.Status -ne 'Stopped') { Stop-Service -Name $Name }
$service.Dispose()
& sc.exe delete $Name
if ($LASTEXITCODE -ne 0) { throw 'Impossible de retirer le service Windows.' }
