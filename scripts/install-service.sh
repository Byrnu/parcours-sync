#!/usr/bin/env sh
# Installe ou met à jour le service systemd et protège son dossier de données.
# Usage : sudo ./scripts/install-service.sh [--path /opt/parcours-sync] [--name parcours-sync]
# Prérequis : systemd, droits root et publication de la plateforme. Quitte sur le premier échec.
set -eu
root=$(CDPATH='' cd -- "$(dirname -- "$0")/.." && pwd)
path=/opt/parcours-sync
name=parcours-sync
case "$(uname -m)" in
  aarch64|arm64) runtime=linux-arm64 ;;
  *) runtime=linux-x64 ;;
esac
while [ "$#" -gt 0 ]; do
  case "$1" in
    --path) [ "$#" -ge 2 ] || exit 1; path=$2; shift ;;
    --name) [ "$#" -ge 2 ] || exit 1; name=$2; shift ;;
    *) printf '%s\n' "Option inconnue : $1" >&2; exit 1 ;;
  esac
  shift
done
[ "$(id -u)" -eq 0 ] || { printf '%s\n' 'Les droits root sont requis.' >&2; exit 1; }
case "$name" in
  ''|[!a-z]*|*[!a-z0-9_-]*) printf '%s\n' 'Nom de service invalide.' >&2; exit 1 ;;
esac
case "$path" in
  /?*) ;;
  *) printf '%s\n' 'Indiquez un dossier absolu.' >&2; exit 1 ;;
esac
[ "$(printf '%s' "$path" | tr -d '\r\n')" = "$path" ] || exit 1
source="$root/publish/$runtime/service"
[ -x "$source/parcours-sync-service" ] || { printf '%s\n' "Publication $runtime introuvable." >&2; exit 1; }
app="$path/service"
data="$path/data"
if ! id "$name" >/dev/null 2>&1; then
  useradd --system --user-group --home-dir "$data" --shell /usr/sbin/nologin "$name"
fi
if systemctl is-active --quiet "$name.service"; then
  systemctl stop "$name.service"
fi
install -d -m 0755 "$app"
install -d -m 0700 -o "$name" -g "$(id -gn "$name")" "$data"
cp -R -- "$source/." "$app/"
chmod 0755 "$app/parcours-sync-service"
escaped_app=$(printf '%s' "$app" | sed 's/\\/\\\\/g; s/"/\\"/g; s/%/%%/g')
escaped_data=$(printf '%s' "$data" | sed 's/\\/\\\\/g; s/"/\\"/g; s/%/%%/g')
cat >"/etc/systemd/system/$name.service" <<EOF
[Unit]
Description=Parcours Sync
After=network-online.target
Wants=network-online.target

[Service]
User=$name
WorkingDirectory="$escaped_app"
ExecStart="$escaped_app/parcours-sync-service" "--DataPath=$escaped_data"
Restart=on-failure
NoNewPrivileges=yes
ProtectSystem=strict
ProtectHome=yes
PrivateTmp=yes
ReadWritePaths="$escaped_data"
Environment=DOTNET_BUNDLE_EXTRACT_BASE_DIR="$escaped_data/runtime"

[Install]
WantedBy=multi-user.target
EOF
systemctl daemon-reload
systemctl enable --now "$name.service"
