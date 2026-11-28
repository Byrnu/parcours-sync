# Choix techniques

> **En bref :** chaque technologie a été retenue pour être **la plus simple à installer et à compiler, sans environnement de développement complet**. Pour compiler : le **SDK .NET 10** et rien d'autre. Pour exécuter : un binaire autonome, sans runtime ni base de données à installer.

## Principe directeur

Un administrateur de système d'information doit pouvoir : (1) cloner le dépôt, (2) lancer un script, (3) obtenir un exécutable qui fonctionne. Donc :

- pas de Node.js, npm, Visual Studio, CMake ni compilateur C ;
- pas de Docker obligatoire (il reste possible) ;
- pas de base de données à installer pour démarrer ;
- pas de dépendance à un service tiers (CDN, police, icônes) à l'exécution.

## Tableau des choix

| Besoin | Choix | Pourquoi c'est simple |
|---|---|---|
| Langage / plateforme | **.NET 10** (LTS) | un SDK unique ; Windows et Linux ; publication autonome |
| Compilation | `dotnet build` / `dotnet publish` | aucun workload, aucun outil externe |
| Exécution | publication **autonome** (*self-contained*) par plateforme (`win-x64`, `linux-x64`, `linux-arm64`) | rien à installer sur le serveur cible |
| Magasin d'état | **SQLite** par défaut (`Microsoft.Data.Sqlite` + `SQLitePCLRaw.bundle_e_sqlite3`) | la bibliothèque native est **embarquée** dans le paquet NuGet : aucun SQLite système |
| Magasin alternatif | **SQL Server** via `Microsoft.Data.SqlClient` (pilote 100 % géré) | aucune installation cliente ; un seul réglage |
| Accès aux données | **EF Core** (un modèle, deux fournisseurs) | migrations versionnées, portabilité |
| Choix du fournisseur | déduit de `Storage:ConnectionString` | une seule chaîne de connexion à fournir |
| Source de données | `Microsoft.Data.SqlClient` | lecture en flux, transaction annulée |
| HTTP | `HttpClient` + `Microsoft.Extensions.Http.Resilience` | reprises et `Retry-After` standard |
| Planification | `BackgroundService` + **Cronos** | une seule petite bibliothèque, aucun planificateur lourd |
| CLI | `System.CommandLine` | bibliothèque officielle |
| Service web | **ASP.NET Core** (API minimale) | inclus dans le SDK ; Kestrel intégré |
| Interface | **React exécuté tel quel dans le navigateur, sans build** | voir ci-dessous |
| Authentification (option) | `Microsoft.Identity.Web` (OIDC, Entra ID) | activée par configuration seulement |
| Secrets | ASP.NET Data Protection | chiffrement local sans dépendance |
| Service système | `UseWindowsService()` / `UseSystemd()` | un binaire, deux modes |
| Scripts | PowerShell 5.1+ et `sh` POSIX | présents d'origine sur Windows / Linux |
| Tests | xUnit | standard du SDK |

## Interface sans étape de build

- Les fichiers `react`, `react-dom` (**18.3.1**, dernière version distribuée en fichiers UMD directement utilisables par un navigateur) et `htm` (gabarits en lieu de JSX) sont **copiés** dans `wwwroot/lib/` avec leurs licences. Aucun CDN, aucun npm.
- Le code applicatif est écrit en **modules ES natifs** et utilise `htm` : aucun JSX, donc aucun transpileur.
- Compromis assumé : pas de TypeScript ni de tree-shaking ; l'interface est petite (9 écrans) et le gain en simplicité d'installation l'emporte. La mise à jour de React se fait en remplaçant les fichiers copiés (procédure dans `docs/lignes-directrices.md`).

## Ce qui est volontairement évité

| Écarté | Raison |
|---|---|
| Blazor / Razor Pages | l'exigence est « React à l'exécution » ; Blazor WebAssembly demande un workload |
| Node.js + Vite/webpack | impose un environnement de développement supplémentaire |
| Quartz.NET / Hangfire | dépendances lourdes pour un besoin d'horaires CRON simples |
| Dapper + scripts SQL maison | migrations et portabilité SQLite/SQL Server mieux servies par EF Core |
| Docker obligatoire | complique l'installation sur un poste de technicien ; fourni en option |
| Serilog / OpenTelemetry | inutiles au départ ; `ILogger` suffit (ajout possible plus tard) |

## Vérification de la contrainte

La contrainte « SDK seul » est vérifiée (et doit le rester) par :

1. une compilation et une publication dans un conteneur `mcr.microsoft.com/dotnet/sdk:10.0` vierge via `scripts/build.sh` ;
2. la même chose sous Windows avec un `PATH` sans Node ni Visual Studio (le script affiche les outils détectés) ;
3. l'exécution du binaire publié dans une image sans runtime .NET (`runtime-deps`) ;
4. un contrôle automatique : aucun `package.json`, aucun `node_modules`, aucune URL externe dans `wwwroot`.
