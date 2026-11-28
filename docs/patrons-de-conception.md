# Patrons de conception

> **En bref :** peu de patrons, appliqués là où ils réduisent vraiment la complexité. Chaque patron ci-dessous indique **où** il vit et **pourquoi**. Ne pas en ajouter par réflexe : la simplicité prime.

| Patron | Où | Pourquoi |
|---|---|---|
| **Pipeline / Template Method** | `SyncRunner` : verrou → run → pour chaque set (lire → classer → exécuter → supprimer) → clôture | l'enchaînement est fixe, les étapes sont substituables et testables isolément |
| **Strategy** | `ISetExecutor` (`RowSetExecutor`, `BatchSetExecutor`) ; `IRowSource` ; `INullHandling` | le mode d'un set (ligne ou lot) change l'algorithme d'envoi, pas le reste |
| **Factory** | `StorageProviderFactory` (déduit SQLite/SQL Server de la chaîne de connexion) ; `SetExecutorFactory` | un seul point de décision, des hôtes qui ne connaissent pas les fournisseurs |
| **Repository + Unit of Work** | `ISyncStore` au-dessus de `SyncDbContext` (EF Core) | le moteur n'importe pas EF Core ; transactions courtes par lot |
| **Decorator / Chaîne de responsabilité** | `DelegatingHandler` de `HttpClient` : authentification → limiteur de débit → reprise (`Retry-After`, 5xx) → journalisation | préoccupations transverses empilées sans toucher au client |
| **Observer** | `IRunObserver` (`RunStarted`, `SetStarted`, `RowChanged`, `Log`, `SetCompleted`, `RunCompleted`) ; implémentations : `StoreRunObserver`, `ConsoleRunObserver`, `SseRunObserver` | le moteur publie ; le magasin, la console et le flux SSE s'abonnent |
| **Null Object / Proxy** | `DryRunParcoursClient` (n'écrit rien, renvoie un résultat simulé) | le mode simulation ne se propage pas en `if` dans le moteur |
| **Options** | `IOptions<T>` validées au démarrage (`ValidateOnStart`) : `StorageOptions`, `SchedulerOptions`, `RetentionOptions`, `EntraOptions` | configuration typée, échec rapide |
| **Result / Outcome** | `ApiOutcome` (`Created`, `Updated`, `Unchanged`, `Rejected(code, detail)`, `Failed(status)`, `Fatal`) | pas d'exceptions pour le flux normal ; sémantique identique à celle de l'API Parcours |
| **State (machine d'états)** | `RunStatus`, `SetRunStatus` : transitions autorisées centralisées | interdit les états incohérents (ex. `succeeded` après `failed`) |
| **Keyed lock** | `ProjectLockProvider` (un `SemaphoreSlim` par projet) | un seul run par projet |
| **Adapter** | `RowToJsonAdapter` (ligne typée → JSON canonique de Parcours) | isole les règles de conversion de types |
| **Composition Root** | `AddParcoursSyncCore(...)` + un `Program.cs` par hôte | l'injection de dépendances est configurée à un seul endroit par hôte |

## Principes appliqués

- **SOLID** : une responsabilité par classe ; dépendre d'interfaces définies dans `Core` ; extension par ajout (nouvelle source, nouveau mode) plutôt que par modification.
- **Séparation lecture/écriture** : les écrans de consultation lisent via des requêtes en lecture seule (`AsNoTracking`, projections vers des DTO).
- **Idempotence** : toute opération de synchronisation peut être rejouée sans effet secondaire (clé stable + `PUT`).
- **Immutabilité** : modèles de domaine en `record` ; pas d'état statique mutable.
- **Fail fast** : validation des définitions au chargement ; erreurs fatales explicites.
- **Pas de sur-ingénierie** : pas de bus de messages, pas de CQRS formel, pas de MediatR, pas de couche « service » vide.

## Anti-patrons à éviter

- Logique de synchronisation dans les hôtes (CLI ou service).
- `static` mutables, singletons cachés, localisateur de services (`IServiceProvider` passé partout).
- Exceptions pour le flux normal (ex. « ligne rejetée »).
- Chargement complet d'un set en mémoire.
- Journaliser une valeur de ligne, une clé d'API ou une chaîne de connexion.
- Dépendre de `DateTime.Now` : passer par `IClock`/`TimeProvider`.
