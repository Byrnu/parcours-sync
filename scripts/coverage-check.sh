#!/usr/bin/env sh
# Vérifie les cinq assemblages du backend dans un rapport Cobertura.
# Usage : ./scripts/coverage-check.sh <rapport-cobertura>
# Prérequis : sh POSIX et awk. Quitte avec 0 si tous les seuils sont atteints, 1 sinon.
set -eu
[ "$#" -eq 1 ] && [ -f "$1" ] || { printf '%s\n' 'Indiquez le rapport Cobertura.' >&2; exit 1; }
awk '
  /<package[[:space:]]/ {
    name = ""; rate = ""
    for (i = 2; i <= NF; i += 2) {
      if ($(i - 1) ~ /name=$/) name = $i
      if ($(i - 1) ~ /line-rate=$/) rate = $i
    }
    if (name ~ /^ParcoursSync\.(Core|Cli|Service|Migrations\.(Sqlite|SqlServer))$/) {
      printf "%s : %.2f %%\n", name, rate * 100
      seen[name]++
      if (rate + 0 != 1 || seen[name] != 1) failure = 1
    }
  }
  END {
    count = 0
    for (name in seen) count++
    if (count != 5 || failure) exit 1
  }
' FS='"' "$1"
