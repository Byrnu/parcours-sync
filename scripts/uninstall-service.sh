#!/usr/bin/env sh
# Retire l'unité systemd et conserve la publication et les données locales.
# Usage : sudo ./scripts/uninstall-service.sh [--name parcours-sync]
# Prérequis : systemd et droits root. Quitte avec une erreur si l’unité ne peut pas être retirée.
set -eu
name=parcours-sync
while [ "$#" -gt 0 ]; do
  case "$1" in
    --name) [ "$#" -ge 2 ] || exit 1; name=$2; shift ;;
    *) printf '%s\n' "Option inconnue : $1" >&2; exit 1 ;;
  esac
  shift
done
[ "$(id -u)" -eq 0 ] || { printf '%s\n' 'Les droits root sont requis.' >&2; exit 1; }
case "$name" in
  ''|[!a-z]*|*[!a-z0-9_-]*) printf '%s\n' 'Nom de service invalide.' >&2; exit 1 ;;
esac
unit="/etc/systemd/system/$name.service"
if [ -f "$unit" ]; then
  systemctl disable --now "$name.service"
  rm -- "$unit"
  systemctl daemon-reload
fi
