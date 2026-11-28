# Modèle de données du magasin d'état

> **En bref :** sept tables. Les définitions de projet sont stockées en JSON ; l'état de synchronisation (`RowStates`) ne contient que des **empreintes**, pas les données des élèves. Le même modèle EF Core sert SQLite et SQL Server.

## Principes

- Identifiants : `Guid` (stockés en texte sous SQLite).
- Dates : `DateTimeOffset` UTC dans le domaine, ticks UTC dans le magasin. Les deux fournisseurs peuvent filtrer et trier ces dates.
- **Aucune donnée personnelle** conservée par défaut : seulement des clés techniques (identifiants externes), des empreintes et des noms de colonnes. L'option `storeValues` d'un set conserve avant/après dans `RowChanges` (désactivée par défaut, voir [sécurité](securite.md)).
- Migrations : `ParcoursSync.Migrations.Sqlite` et `ParcoursSync.Migrations.SqlServer`, appliquées au démarrage (`Migrate`).

## Tables

### `Projects`

| Colonne | Type | Remarque |
|---|---|---|
| `Id` | guid, PK | |
| `Name` | texte (unique) | |
| `Enabled` | bool | le planificateur ignore les projets désactivés |
| `Cron` | texte | 5 ou 6 champs |
| `TimeZone` | texte | identifiant IANA |
| `Definition` | texte (JSON) | connexion source, cible Parcours, sets ; secrets chiffrés |
| `Version` | int | version du schéma de la définition |
| `CreatedAt`, `UpdatedAt` | date | |

### `Runs`

| Colonne | Type | Remarque |
|---|---|---|
| `Id` | guid, PK | |
| `ProjectId` | guid, FK | |
| `Trigger` | texte | `schedule`, `manual`, `cli` |
| `Status` | texte | `running`, `succeeded`, `partial`, `failed`, `cancelled` |
| `IsFull`, `IsDryRun` | bool | |
| `StartedAt`, `EndedAt` | date | |
| `Error` | texte, nullable | message de l'erreur fatale |
| `Host`, `Version` | texte | machine et version de l'application |

### `SetRuns`

| Colonne | Type | Remarque |
|---|---|---|
| `Id` | guid, PK | |
| `RunId` | guid, FK | |
| `SetId` | guid | identifiant **stable** du set (survit à un renommage) |
| `Name`, `Position` | texte, int | nom et rang au moment du run |
| `Status` | texte | `pending`, `running`, `succeeded`, `partial`, `failed`, `skipped`, `cancelled` |
| `RowsRead`, `New`, `Changed`, `Unchanged`, `Removed`, `Failed` | int | compteurs |
| `StartedAt`, `EndedAt` | date | |
| `Error` | texte, nullable | |

### `RowStates` (état « dernier synchronisé avec succès »)

| Colonne | Type | Remarque |
|---|---|---|
| `ProjectId`, `SetId`, `KeyHash` | PK composite | `KeyHash` = SHA-256 hexadécimal de la clé ; longueur d'index fixe |
| `RowKey` | texte | 1re colonne, sous sa forme canonique |
| `RowHash` | texte(64) | SHA-256 hexadécimal de la ligne |
| `ColumnHashes` | texte (JSON) | `{nomColonne: hash}` pour montrer *quelles* colonnes ont changé |
| `ShapeHash` | texte(64) | empreinte hexadécimale de la liste des noms de colonnes |
| `DeletePath` | texte, nullable | chemin de suppression rendu au dernier succès |
| `LastSeenRunId` | guid | dernier run réel où la ligne a été observée, même si elle est inchangée ou rejetée |
| `MissingRecorded` | bool | absence déjà signalée quand `onMissing` vaut `ignore` |
| `SyncedAt` | date | |
| `ProtectedValues` | texte, nullable | dernier corps réussi, chiffré et conservé seulement si `storeValues` est actif |

Index : `(ProjectId, SetId, LastSeenRunId)` pour trouver les lignes disparues.

### `RowChanges`

| Colonne | Type | Remarque |
|---|---|---|
| `Id` | bigint, PK | |
| `RunId`, `SetRunId` | guid, FK | |
| `RowKey` | texte | |
| `ChangeType` | texte | `new`, `changed`, `removed`, `failed` (les `unchanged` ne sont **pas** enregistrées : compteur seulement) |
| `ChangedColumns` | texte (JSON) | liste de noms de colonnes |
| `HttpStatus` | int, nullable | |
| `ErrorCode`, `ErrorMessage` | texte, nullable | code stable et message public sans valeurs de la ligne |
| `Attempts` | int | nombre de tentatives |
| `Before`, `After` | texte, nullable | valeurs chiffrées si `storeValues` est actif |

Index : `(SetRunId, ChangeType)`.

### `LogEntries`

| Colonne | Type |
|---|---|
| `Id` | bigint, PK |
| `RunId` | guid, FK |
| `SetRunId` | guid, nullable |
| `At` | date |
| `Level` | texte (`debug`, `info`, `warn`, `error`) |
| `Message` | texte |

### `Settings` (clé / valeur)

Réglages modifiables depuis l'interface (rétention, avertissements masqués). Les clés de chiffrement **ne sont pas** ici : elles sont dans le dossier de données (`keys/`).

## Rétention

Purge quotidienne des runs terminés depuis plus de N jours (et en cascade de leurs sets, changements et journaux). Les empreintes de `RowStates` restent utilisables après cette purge. Les valeurs optionnelles du dernier envoi expirent selon la même durée.

## Compatibilité SQLite / SQL Server

- Types portables seulement (pas de type spécifique à un fournisseur dans le modèle).
- Le fournisseur est déduit de la chaîne de connexion (`Storage:ConnectionString`) ; voir [choix techniques](choix-techniques.md).
- Les tests d'intégration du magasin s'exécutent sur les **deux** fournisseurs.
