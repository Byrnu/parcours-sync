# Déploiement

> **En bref :** compilez avec le script (SDK .NET 10 seul), puis installez le service avec le script de votre plateforme. Un seul binaire, SQLite par défaut ; SQL Server si vous fournissez une chaîne de connexion.

## 1. Compiler

| Plateforme | Commande | Résultat |
|---|---|---|
| Windows | `./scripts/build.ps1` | `publish/win-x64/` |
| Linux | `./scripts/build.sh` | `publish/linux-x64/` (ou `linux-arm64`) |

Options des scripts : `-Runtime` / `--runtime` (autre plateforme), `-SkipTests` / `--skip-tests`. Les scripts vérifient la présence du SDK, affichent les outils détectés, exécutent les tests puis publient en autonome.

Chaque dossier de plateforme contient `cli/` avec `parcours-sync` et `service/` avec `parcours-sync-service`, l'interface et l'aide locale. Les binaires Windows portent l'extension `.exe`.

## 2. Configuration

Fichier `appsettings.Production.json` (à côté de l'exécutable) ou variables d'environnement (`Section__Cle`).

| Clé | Défaut | Description |
|---|---|---|
| `Storage:ConnectionString` | `Data Source=data/parcours-sync.db` | SQLite par défaut ; une chaîne SQL Server (`Server=…;Database=…;…`) bascule automatiquement |
| `Server:Urls` | `http://127.0.0.1:5280` | adresse d'écoute |
| `Server:AllowAnonymousRemote` | `false` | autorise l'écoute non locale sans Entra (déconseillé) |
| `Scheduler:Enabled` | `true` | désactive le déclenchement par horaire (utile en test) |
| `Retention:Days` | `90` | durée de conservation des exécutions |
| `Authentication:Entra:*` | désactivé | voir [Entra](entra.md) |
| `DataProtection:KeysPath` | `data/keys` | clés de chiffrement des secrets saisis dans l'interface |

Le service essaie les formats de connexion reconnus par les fournisseurs. Lorsque la chaîne ne contient qu'une source de données et utilise la forme acceptée par SQLite, SQLite est retenu. Pour SQL Server, les paramètres du serveur et du catalogue rendent le fournisseur explicite.

**Dossier de données** (`data/`) : base SQLite, clés de chiffrement. À **sauvegarder** (sans les clés, les secrets enregistrés deviennent illisibles) et à protéger (droits du compte de service uniquement).

### Fichiers de configuration versionnés

| Fichier | Rôle |
|---|---|
| `global.json` | Sélectionne le SDK .NET 10. La stratégie `latestFeature` accepte une bande de fonctionnalités plus récente au sein de cette version majeure et mineure. |
| `src/ParcoursSync.Service/appsettings.json` | Définit les niveaux de journalisation par défaut et le filtre d’hôtes HTTP. L’adresse d’écoute est déterminée par `Server:Urls`. |
| `src/ParcoursSync.Service/appsettings.Development.json` | Configure les niveaux de journalisation lorsque l’environnement ASP.NET Core est `Development`. |
| `src/ParcoursSync.Service/Properties/launchSettings.json` | Définit les profils HTTP et HTTPS des outils de lancement locaux. Le service lit sa propre configuration d’écoute au démarrage. |

## 3. Windows (service)

```powershell
./scripts/install-service.ps1 -Path C:\ParcoursSync -Name ParcoursSync   # droits administrateur
Start-Service ParcoursSync
./scripts/uninstall-service.ps1 -Name ParcoursSync
```

Le script copie la publication, crée le service (démarrage automatique, compte dédié recommandé), règle les droits du dossier de données et démarre le service. Il est **idempotent**.

## 4. Linux (systemd)

```sh
sudo ./scripts/install-service.sh --path /opt/parcours-sync --name parcours-sync
sudo systemctl status parcours-sync
sudo ./scripts/uninstall-service.sh --name parcours-sync
```

Le script crée un utilisateur système sans connexion, installe l'unité systemd (redémarrage automatique, durcissement : `NoNewPrivileges`, `ProtectSystem=strict`, `ReadWritePaths` limité au dossier de données), puis l'active.

## 5. Docker (option)

Une image est fournie (`Dockerfile` à la racine) : publication autonome dans `mcr.microsoft.com/dotnet/runtime-deps`. Monter `/app/data` sur un volume. Les secrets passent par variables d'environnement.

Pour exposer le port du conteneur, configurez l'adresse d'écoute et l'authentification Entra. Pour un essai sur le poste local, activez explicitement `Server__AllowAnonymousRemote` et publiez le port Docker sur `127.0.0.1` seulement.

## 6. Ligne de commande seule

La CLI (`parcours-sync`) lit un fichier de projet JSON et utilise son propre magasin SQLite par défaut. L'option `--data-path` fixe le dossier local. Pour SQL Server, placez la chaîne dans `Storage__ConnectionString` ou passez une référence de variable d'environnement à `--storage`. Le code de sortie vaut `0` pour un succès, `2` pour un résultat partiel et `1` pour un échec ou une annulation.

`validate` vérifie aussi les colonnes de la source. Utilisez `validate --offline` pour vérifier le format seulement. `run --json` renvoie l'exécution et ses sets avec leurs compteurs. `runs --json` renvoie l'historique, filtrable avec `--project`. `export <projet> <fichier>` retire les secrets directs et conserve les références d'environnement.

## 7. Mise à jour

1. Arrêter le service. 2. Remplacer les fichiers publiés (pas `data/`). 3. Redémarrer : les migrations du magasin s'appliquent au démarrage. Sauvegarder `data/` avant toute mise à jour majeure.

## 8. Sauvegarde et reprise

L'état (`RowStates`) est reconstructible : en cas de perte, un run **complet** (`--full`) renvoie tout (les `PUT` sont idempotents) et reconstitue l'état. Seul l'historique est perdu.
