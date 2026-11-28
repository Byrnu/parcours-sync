#!/usr/bin/env sh
# Contrôles de sécurité standard du dépôt (équivalent de security-check.ps1).
#
# 1. Vulnérabilités connues dans les dépendances NuGet (directes et transitives).
# 2. Secrets en clair (clés d'API, clés privées, jetons, chaînes de connexion avec mot de passe).
# 3. Interface web : aucune ressource externe, aucun JavaScript dangereux, aucun outillage Node.
# 4. Intégrité des bibliothèques JavaScript copiées (sommes de contrôle).
# 5. Réglages dangereux dans les fichiers de configuration.
#
# Code de sortie : 0 = tout est conforme, 1 = au moins un contrôle a échoué.
# Prérequis : le SDK .NET et un shell POSIX (grep, find, sha256sum).

set -eu

racine="$(cd "$(dirname "$0")/.." && pwd)"
cd "$racine"

echec=0
signaler() {
  echo "ÉCHEC : $1" >&2
  echec=1
}

# Liste des fichiers texte à inspecter (hors sorties de compilation, dépôt git et ces scripts,
# dont les motifs de recherche seraient eux-mêmes détectés).
fichiers() {
  find . -type f \
    ! -path './.git/*' ! -path '*/bin/*' ! -path '*/obj/*' ! -path '*/publish/*' \
    ! -path '*/node_modules/*' ! -path './data/*' \
    ! -name 'security-check.sh' ! -name 'security-check.ps1' \
    "$@"
}

echo "== 1/5 Vulnérabilités des dépendances NuGet =="
dotnet restore ParcoursSync.slnx --nologo -v q
sortie="$(dotnet list ParcoursSync.slnx package --vulnerable --include-transitive 2>&1)" \
  || signaler "impossible d'interroger les sources NuGet (échec fermé)"
echo "$sortie"
if echo "$sortie" | grep -q "has the following vulnerable packages"; then
  signaler "des dépendances vulnérables sont référencées"
fi

echo "== 2/5 Secrets en clair =="
motifs='csf_[0-9a-fA-F]{64}'
motifs="$motifs|-----BEGIN [A-Z ]*PRIVATE KEY-----"
motifs="$motifs|AKIA[0-9A-Z]{16}"
motifs="$motifs|xox[baprs]-[0-9A-Za-z-]{10,}"
motifs="$motifs|gh[pousr]_[A-Za-z0-9]{36,}"
motifs="$motifs|eyJ[A-Za-z0-9_-]{20,}\.eyJ[A-Za-z0-9_-]{20,}"
motifs="$motifs|(Password|Pwd)[[:space:]]*=[[:space:]]*[^;\"'\$\{[:space:]<]{3,}"
motifs="$motifs|\"(ClientSecret|ApiKey|Secret|Token)\"[[:space:]]*:[[:space:]]*\"[^\"\$<]{8,}\""
trouves="$(fichiers -print0 | xargs -0 grep -InE "$motifs" 2>/dev/null || true)"
if [ -n "$trouves" ]; then
  # On n'affiche que fichier:ligne, jamais la valeur détectée.
  echo "$trouves" | cut -d: -f1,2 >&2
  signaler "motifs ressemblant à des secrets"
fi

echo "== 3/5 Interface web =="
web="src/ParcoursSync.Service/wwwroot"
if [ -d "$web" ]; then
  # Aucune URL absolue dans le code applicatif (hors lib/ et SVG) : pas de CDN, pas de ressource tierce.
  externes="$(find "$web" -type f \( -name '*.js' -o -name '*.html' -o -name '*.css' \) ! -path "$web/lib/*" \
    -print0 | xargs -0 grep -InE 'https?://' 2>/dev/null || true)"
  [ -z "$externes" ] || { echo "$externes" | cut -d: -f1,2 >&2; signaler "ressource externe référencée dans l'interface"; }

  dangereux="$(find "$web" -type f -name '*.js' ! -path "$web/lib/*" \
    -print0 | xargs -0 grep -InE 'dangerouslySetInnerHTML|\beval\(|new Function\(|document\.write\(|\.innerHTML[[:space:]]*=' 2>/dev/null || true)"
  [ -z "$dangereux" ] || { echo "$dangereux" | cut -d: -f1,2 >&2; signaler "JavaScript dangereux dans l'interface"; }
fi
if [ -n "$(find . -type f \( -name package.json -o -name package-lock.json -o -name yarn.lock -o -name pnpm-lock.yaml \) ! -path './.git/*' -print -quit)" ]; then
  signaler "outillage Node détecté (l'interface doit rester sans build)"
fi
if [ -n "$(find . -type d -name node_modules ! -path './.git/*' -print -quit)" ]; then
  signaler "dossier node_modules détecté"
fi

echo "== 4/5 Intégrité des bibliothèques JavaScript =="
if [ -f "$web/lib/CHECKSUMS.txt" ]; then
  (cd "$web/lib" && sha256sum -c CHECKSUMS.txt) || signaler "somme de contrôle invalide dans wwwroot/lib"
else
  echo "(aucune bibliothèque copiée pour l'instant)"
fi

echo "== 5/5 Réglages de configuration =="
dangereux="$(fichiers \( -name 'appsettings*.json' \) -print0 \
  | xargs -0 grep -InE '"AllowAnonymousRemote"[[:space:]]*:[[:space:]]*true' 2>/dev/null || true)"
[ -z "$dangereux" ] || { echo "$dangereux" | cut -d: -f1,2 >&2; signaler "AllowAnonymousRemote activé dans un fichier versionné"; }

if [ "$echec" -ne 0 ]; then
  echo "Contrôles de sécurité : ÉCHEC" >&2
  exit 1
fi
echo "Contrôles de sécurité : OK"
