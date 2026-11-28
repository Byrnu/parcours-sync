<#
.SYNOPSIS
    Contrôles de sécurité standard du dépôt (équivalent de security-check.sh).

.DESCRIPTION
    1. Vulnérabilités connues dans les dépendances NuGet (directes et transitives).
    2. Secrets en clair (clés d'API, clés privées, jetons, chaînes de connexion avec mot de passe).
    3. Interface web : aucune ressource externe, aucun JavaScript dangereux, aucun outillage Node.
    4. Intégrité des bibliothèques JavaScript copiées (sommes de contrôle).
    5. Réglages dangereux dans les fichiers de configuration.

    Code de sortie : 0 = tout est conforme, 1 = au moins un contrôle a échoué.
    Prérequis : le SDK .NET et PowerShell 5.1 ou plus récent.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$racine = Split-Path -Parent $PSScriptRoot
Set-Location $racine

$script:echec = $false
# Enregistre un échec sans interrompre les autres contrôles.
function Write-Echec([string]$message) {
    Write-Host "ÉCHEC : $message" -ForegroundColor Red
    $script:echec = $true
}

# Fichiers texte à inspecter (hors sorties de compilation, dépôt git et ces scripts).
function Get-FichiersAInspecter {
    Get-ChildItem -Path $racine -Recurse -File -Force |
        Where-Object {
            $_.FullName -notmatch '[\\/](\.git|bin|obj|publish|node_modules|data)[\\/]' -and
            $_.Name -notin @('security-check.sh', 'security-check.ps1')
        }
}

Write-Host '== 1/5 Vulnérabilités des dépendances NuGet =='
dotnet restore ParcoursSync.slnx --nologo -v q
if ($LASTEXITCODE -ne 0) { Write-Echec 'restauration impossible' }
$sortie = dotnet list ParcoursSync.slnx package --vulnerable --include-transitive 2>&1 | Out-String
if ($LASTEXITCODE -ne 0) { Write-Echec "impossible d'interroger les sources NuGet (échec fermé)" }
Write-Host $sortie
if ($sortie -match 'has the following vulnerable packages') {
    Write-Echec 'des dépendances vulnérables sont référencées'
}

Write-Host '== 2/5 Secrets en clair =='
$motifs = @(
    'csf_[0-9a-fA-F]{64}',
    '-----BEGIN [A-Z ]*PRIVATE KEY-----',
    'AKIA[0-9A-Z]{16}',
    'xox[baprs]-[0-9A-Za-z-]{10,}',
    'gh[pousr]_[A-Za-z0-9]{36,}',
    'eyJ[A-Za-z0-9_-]{20,}\.eyJ[A-Za-z0-9_-]{20,}',
    '(Password|Pwd)\s*=\s*[^;"''${\s<]{3,}',
    '"(ClientSecret|ApiKey|Secret|Token)"\s*:\s*"[^"$<]{8,}"'
) -join '|'
$suspects = Get-FichiersAInspecter |
    Select-String -Pattern $motifs -CaseSensitive:$false -ErrorAction SilentlyContinue
if ($suspects) {
    # On n'affiche que fichier:ligne, jamais la valeur détectée.
    $suspects | ForEach-Object { Write-Host ("{0}:{1}" -f $_.Path, $_.LineNumber) -ForegroundColor Red }
    Write-Echec 'motifs ressemblant à des secrets'
}

Write-Host '== 3/5 Interface web =='
$web = Join-Path $racine 'src/ParcoursSync.Service/wwwroot'
if (Test-Path $web) {
    $applicatif = Get-ChildItem -Path $web -Recurse -File |
        Where-Object { $_.FullName -notmatch '[\\/]lib[\\/]' }

    # Aucune URL absolue dans le code applicatif (hors lib/ et SVG) : pas de CDN, pas de ressource tierce.
    $externes = $applicatif | Where-Object { $_.Extension -in '.js', '.html', '.css' } |
        Select-String -Pattern 'https?://'
    if ($externes) {
        $externes | ForEach-Object { Write-Host ("{0}:{1}" -f $_.Path, $_.LineNumber) -ForegroundColor Red }
        Write-Echec "ressource externe référencée dans l'interface"
    }

    $dangereux = $applicatif | Where-Object { $_.Extension -eq '.js' } |
        Select-String -Pattern 'dangerouslySetInnerHTML|\beval\(|new Function\(|document\.write\(|\.innerHTML\s*='
    if ($dangereux) {
        $dangereux | ForEach-Object { Write-Host ("{0}:{1}" -f $_.Path, $_.LineNumber) -ForegroundColor Red }
        Write-Echec "JavaScript dangereux dans l'interface"
    }
}
$node = Get-ChildItem -Path $racine -Recurse -Force -ErrorAction SilentlyContinue |
    Where-Object {
        $_.FullName -notmatch '[\\/]\.git[\\/]' -and
        ($_.Name -in 'package.json', 'package-lock.json', 'yarn.lock', 'pnpm-lock.yaml' -or
         ($_.PSIsContainer -and $_.Name -eq 'node_modules'))
    }
if ($node) { Write-Echec "outillage Node détecté (l'interface doit rester sans build)" }

Write-Host '== 4/5 Intégrité des bibliothèques JavaScript =='
$sommes = Join-Path $web 'lib/CHECKSUMS.txt'
if (Test-Path $sommes) {
    foreach ($ligne in Get-Content $sommes | Where-Object { $_.Trim() }) {
        # Format sha256sum : « <hash>  <fichier> » (le fichier peut être précédé de « * »).
        $hash, $nom = $ligne -split '\s+\*?', 2
        $fichier = Join-Path (Join-Path $web 'lib') $nom
        if (-not (Test-Path $fichier) -or
            (Get-FileHash $fichier -Algorithm SHA256).Hash -ne $hash.ToUpperInvariant()) {
            Write-Echec "somme de contrôle invalide : $nom"
        }
    }
} else {
    Write-Host '(aucune bibliothèque copiée pour l''instant)'
}

Write-Host '== 5/5 Réglages de configuration =='
$config = Get-FichiersAInspecter | Where-Object { $_.Name -like 'appsettings*.json' } |
    Select-String -Pattern '"AllowAnonymousRemote"\s*:\s*true'
if ($config) {
    $config | ForEach-Object { Write-Host ("{0}:{1}" -f $_.Path, $_.LineNumber) -ForegroundColor Red }
    Write-Echec 'AllowAnonymousRemote activé dans un fichier versionné'
}

if ($script:echec) {
    Write-Host 'Contrôles de sécurité : ÉCHEC' -ForegroundColor Red
    exit 1
}
Write-Host 'Contrôles de sécurité : OK' -ForegroundColor Green
