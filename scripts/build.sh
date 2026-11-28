#!/usr/bin/env sh
# Compile, teste et publie la CLI et le service avec le SDK .NET.
# Usage : ./scripts/build.sh [--runtime linux-x64|linux-arm64] [--skip-tests]
# Prérequis : SDK .NET de la solution. Un échec de compilation, de test ou de publication arrête le script.
set -eu
cd "$(CDPATH='' cd -- "$(dirname -- "$0")/.." && pwd)"
case "$(uname -m)" in
  aarch64|arm64) runtime=linux-arm64 ;;
  *) runtime=linux-x64 ;;
esac
skip_tests=false
while [ "$#" -gt 0 ]; do
  case "$1" in
    --runtime) [ "$#" -ge 2 ] || exit 1; runtime=$2; shift ;;
    --skip-tests) skip_tests=true ;;
    *) printf '%s\n' "Option inconnue : $1" >&2; exit 1 ;;
  esac
  shift
done
case "$runtime" in
  win-x64) extension=.exe ;;
  linux-x64|linux-arm64) extension= ;;
  *) printf '%s\n' 'Plateforme de publication inconnue.' >&2; exit 1 ;;
esac
sdk=$(dotnet --version)
case "$sdk" in
  10.*) printf 'SDK .NET %s\n' "$sdk" ;;
  *) printf '%s\n' 'Le SDK .NET 10 est requis.' >&2; exit 1 ;;
esac
dotnet build ParcoursSync.slnx -c Release -warnaserror --nologo
if [ "$skip_tests" = false ]; then
  dotnet test ParcoursSync.slnx -c Release --no-build --nologo
fi
publish() {
  project=$1
  folder="publish/$runtime/$2"
  dotnet publish "src/$project" -c Release -r "$runtime" --self-contained true \
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -o "$folder" --nologo
  mv -f -- "$folder/$project$extension" "$folder/$3$extension"
}
publish ParcoursSync.Cli cli parcours-sync
publish ParcoursSync.Service service parcours-sync-service
