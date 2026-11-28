<#
.SYNOPSIS
    Vérifie que chaque assemblage du backend atteint 100 % de lignes couvertes.

.PARAMETER Report
    Chemin du rapport Cobertura produit par la suite de tests.

.EXAMPLE
    ./scripts/coverage-check.ps1 -Report TestResults/coverage.cobertura.xml

.NOTES
    Renvoie 0 si les cinq assemblages ont toutes leurs lignes couvertes et 1 si le seuil échoue.
#>
[CmdletBinding()]
param([Parameter(Mandatory, Position = 0)][string]$Report)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
[xml]$coverage = Get-Content -Raw -LiteralPath $Report
$failed = $false
foreach ($name in @('ParcoursSync.Core', 'ParcoursSync.Cli', 'ParcoursSync.Service',
                    'ParcoursSync.Migrations.Sqlite', 'ParcoursSync.Migrations.SqlServer')) {
    $assembly = @($coverage.coverage.packages.package | Where-Object name -eq $name)
    $rate = if ($assembly.Count -eq 1) { [double]::Parse($assembly[0].'line-rate', [Globalization.CultureInfo]::InvariantCulture) } else { 0 }
    Write-Host ('{0} : {1:P2}' -f $name, $rate)
    if ($rate -ne 1) { $failed = $true }
}
if ($failed) { exit 1 }
exit 0
