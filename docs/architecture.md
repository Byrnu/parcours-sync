# Architecture

> **En bref :** un moteur unique (`ParcoursSync.Core`) lit des lignes dans une base source, détecte les changements par empreinte, et appelle l'API Parcours. Deux hôtes minces l'utilisent : la CLI et le service web. L'état (empreintes, runs, changements, journaux) vit dans SQLite par défaut, ou SQL Server.

## 1. Vue d'ensemble

```
                    ┌──────────────────────────────────────────────┐
  Navigateur ─────► │ ParcoursSync.Service                          │
  (React sans build)│  API minimale JSON · Scheduler (CRON) · Auth  │
                    └──────────────┬───────────────────────────────┘
  Terminal ───────► ParcoursSync.Cli │
                         │          │
                         ▼          ▼
                    ┌──────────────────────────────────────────────┐
                    │ ParcoursSync.Core                             │
                    │  Domaine · Moteur · Infrastructure            │
                    └───┬───────────────┬──────────────┬───────────┘
                        │               │              │
                        ▼               ▼              ▼
                 Base source      API Parcours     Magasin d'état
                 (SQL Server,     (HTTPS, clé      (SQLite par défaut,
                  lecture seule)   Bearer)          ou SQL Server)
```

## 2. Projets de la solution

| Projet | Rôle | Dépend de |
|---|---|---|
| `ParcoursSync.Core` | Domaine, moteur, accès source, client Parcours, magasin d'état | — |
| `ParcoursSync.Migrations.Sqlite` | Migrations EF Core du magasin pour SQLite | Core |
| `ParcoursSync.Migrations.SqlServer` | Migrations EF Core du magasin pour SQL Server | Core |
| `ParcoursSync.Cli` | Commandes `init`, `validate`, `test-connection`, `run`, `runs`, `export`, `import` | Core, migrations |
| `ParcoursSync.Service` | API minimale, planificateur, authentification, interface web statique | Core, migrations |
| `ParcoursSync.Tests` | Tests xUnit (unitaires et d'intégration) | Core |

**Règle de dépendance :** `Core` ne dépend d'aucun hôte. Les hôtes ne contiennent aucune logique de synchronisation : ils composent (injection de dépendances), configurent et affichent.

## 3. Couches de `ParcoursSync.Core`

```
Core/
  Domain/            modèles purs, sans dépendance : Project, SyncSet, RequestTemplate,
                     RunStatus, ChangeType, RowKey, RowSnapshot…
  Engine/            SyncRunner, SetExecutor (ligne | lot), ChangeDetector, RowHasher,
                     RequestRenderer, ProjectLockProvider, IRunObserver
  Sources/           IRowSource + SqlServerRowSource (lecture en flux, transaction annulée)
  Parcours/          IParcoursClient + ParcoursClient, DryRunParcoursClient,
                     ApiOutcome, ProblemDetails, handlers HTTP (auth, limiteur, reprise)
  Storage/           ISyncStore, SyncDbContext (EF Core), StorageProviderFactory,
                     entités de persistance
  Security/          ISecretProtector (Data Protection ou variables d'environnement)
  Scheduling/        CronSchedule (Cronos), IClock
  Configuration/     options fortement typées, validation des définitions
```

- **Domaine** : aucun accès réseau ni disque. Testable sans mock.
- **Moteur** : orchestre, ne connaît ni EF Core ni `HttpClient` (il parle aux interfaces).
- **Infrastructure** (`Sources`, `Parcours`, `Storage`, `Security`) : implémentations des interfaces.

## 4. Déroulement d'un run

```
Déclencheur (CRON | « exécuter maintenant » | CLI)
   │
   ▼
SyncRunner.RunAsync(project, options)
   1. Prendre le verrou du projet (refus si un run est déjà en cours)
   2. Créer Run (Running) ; notifier les observateurs
   3. Pour chaque set, dans l'ordre :
        a. Créer SetRun (Running)
        b. IRowSource lit les lignes en flux (1re colonne = clé) et prépare un fichier temporaire chiffré
        c. ChangeDetector compare chaque ligne à RowState
             → new | changed | unchanged   (+ removed : clés vues au run précédent, absentes)
        d. SetExecutor envoie new/changed (ligne par ligne ou par lots)
             - succès  → RowState mis à jour (hash, chemin de suppression)
             - échec   → RowChange(failed) ; RowState inchangé (rejoué au prochain run)
        e. onMissing = delete → appelle la requête de suppression pour les « removed »
        f. Clôturer SetRun ; si échec ET stopOnError → marquer les sets suivants « skipped »
   4. Clôturer Run : succeeded | partial | failed | cancelled
   5. Libérer le verrou
```

Règles :

- **Erreur fatale** (401/403 de l'API, API désactivée, base source injoignable) : le run s'arrête, quel que soit `stopOnError`, car toutes les lignes échoueraient.
- **Annulation** : `CancellationToken` propagé partout ; l'arrêt du service termine proprement le run en cours (`cancelled`).
- **Idempotence** : les `PUT` de Parcours sont idempotents ; rejouer un run interrompu est sans danger.
- **Dry-run** : lit la source, classe les lignes, enregistre les changements « prévus » mais n'appelle pas l'API d'écriture et ne modifie pas `RowState`.
- **Préparation** des lignes en une seule lecture. Le fichier chiffré est supprimé à sa fermeture et sa clé reste en mémoire pour la durée du set. Le moteur attend la fin de la lecture et la validation des clés avant le premier appel Parcours.

## 4 bis. Détection des changements

Voir [format des sets](format-des-sets.md#détection-des-changements) pour la sérialisation canonique et les empreintes par colonne.

## 5. Planification (service)

- Un `BackgroundService` calcule le prochain déclenchement de chaque projet activé (Cronos, fuseau IANA propre au projet).
- Un seul run par projet à la fois ; un déclenchement manqué pendant un run est **ignoré et journalisé** (pas de rattrapage en rafale).
- Au démarrage, les runs restés `Running` (arrêt brutal) sont marqués `failed` (« interrompu »).
- Rétention : les runs, changements et journaux de plus de N jours (défaut 90) sont purgés chaque nuit.

## 6. Configuration

Hiérarchie standard .NET : `appsettings.json` < variables d'environnement < arguments. Sections : `Storage`, `Scheduler`, `Retention`, `Authentication:Entra`, `Server`. Détails dans [déploiement](deploiement.md). Les définitions de projet vivent dans le magasin (ou en fichiers JSON pour la CLI).

## 7. Observabilité

- Journaux structurés via `ILogger` (console), plus un enregistrement **par run** dans le magasin (`LogEntries`) consultable dans l'interface.
- **Jamais** de valeur de ligne, de clé d'API ni de chaîne de connexion dans les journaux (voir [sécurité](securite.md)).
- `GET /health` (vivant) et `GET /health/ready` (magasin accessible).

## 8. Évolutions prévues, hors périmètre initial

Sources autres que SQL Server, notifications (courriel/Teams) en cas d'échec, export des métriques (OpenTelemetry), exécution distribuée.
