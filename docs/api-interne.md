# API interne du service

> **En bref :** l'interface web est un client de cette API JSON (même origine). Toutes les routes sont sous `/api`, protégées par l'authentification configurée (Entra optionnel) ; les écritures exigent le rôle `ParcoursSync.Admin`, les lectures `ParcoursSync.Reader` ou `Admin`.

## Conventions

- JSON camelCase, dates ISO 8601 UTC.
- Erreurs : `application/problem+json` (RFC 9457) avec `code` stable.
- Pagination : `page` (1…) et `pageSize` (≤ 200) ; réponse `{ items, total }`.
- Protection CSRF : jeton antiforgery (en-tête `X-CSRF-TOKEN`) sur les écritures.
- Les secrets (`apiKey`, `connectionString`) ne sont **jamais** renvoyés : le champ vaut `"••••"` ou `null` (« non défini »).

## Routes

| Méthode | Route | Rôle | Description |
|---|---|---|---|
| GET | `/api/status` | Reader | version, fournisseur du magasin (`sqlite` / `sqlserver`), Entra actif ?, heure serveur, projets, prochains runs |
| GET | `/api/me` | Reader | utilisateur courant et rôles |
| GET | `/api/antiforgery` | Reader | cookie et jeton à envoyer dans `X-CSRF-TOKEN` |
| GET | `/api/projects` | Reader | liste : nom, activé, CRON, prochain run, dernier run (état) |
| POST | `/api/projects` | Admin | création |
| GET | `/api/projects/{id}` | Reader | définition (secrets masqués) |
| PUT | `/api/projects/{id}` | Admin | remplacement ; un secret masqué (`••••`) conserve l'existant |
| DELETE | `/api/projects/{id}` | Admin | suppression (avec son état et son historique) après confirmation |
| POST | `/api/projects/{id}/duplicate` | Admin | copie sans secrets |
| GET | `/api/projects/{id}/export` | Admin | JSON du projet sans secrets |
| POST | `/api/projects/import` | Admin | création depuis un JSON |
| POST | `/api/projects/{id}/test-connections` | Admin | teste la source et l'API Parcours ; renvoie un résultat par cible |
| POST | `/api/projects/test-connections` | Admin | teste les connexions d'une définition non enregistrée |
| POST | `/api/projects/{id}/sets/{setId}/preview?limit=` | Admin | exécute la requête et renvoie `{ columns, rows, path, errors, limit, truncated }` (lecture seule ; lignes non conservées). `limit` : `25`, `100`, `250` ou `0` (toutes les lignes, plafonnées à 20 000 : `truncated` vaut alors `true`) ; absent : 10. Autre valeur : 400 `preview.invalid_limit`. Délai de lecture borné à 15 s (120 s pour `0`) |
| POST | `/api/projects/preview` | Admin | aperçu d'un set non enregistré (corps `{ project, set, limit? }`, mêmes règles) |
| POST | `/api/projects/{id}/run` | Admin | corps `{ full, dryRun, setIds? }` ; 202 + `Location` du run ; 409 si un run est en cours |
| POST | `/api/runs/{id}/cancel` | Admin | demande d'annulation |
| GET | `/api/runs` | Reader | filtres `projectId`, `status`, `from`, `to`, pagination |
| GET | `/api/runs/{id}` | Reader | run + `SetRuns` (compteurs, états) |
| GET | `/api/runs/{id}/sets/{setRunId}/changes` | Reader | filtres `type` (`new`/`changed`/`removed`/`failed`), `q` (clé), pagination |
| GET | `/api/runs/{id}/sets/{setRunId}/changes.csv` | Reader | export CSV filtré sans valeurs avant/après |
| GET | `/api/runs/{id}/logs` | Reader | filtres `level`, `setRunId`, pagination |
| GET | `/api/runs/{id}/stream` | Reader | flux Server-Sent Events : progression d'un run en cours (compteurs, états, journaux) |
| GET | `/api/schedule` | Reader | trois prochains déclenchements d'un horaire et d'un fuseau |
| GET | `/api/settings` | Reader | fournisseur, rétention, version et état de l'authentification |
| PUT | `/api/settings/retention` | Admin | modifie la rétention (corps `{ days }`) |
| POST | `/api/storage/test` | Admin | teste la connexion au magasin |
| GET | `/api/help/{topic}` | Reader | documentation locale rendue en HTML |
| GET | `/health`, `/health/ready` | public | sondes |

## Flux de progression (SSE)

Événements `set-started`, `set-progress` (compteurs cumulés), `set-completed`, `log`, `run-completed`. L'interface se rabat sur une interrogation toutes les 3 s si le flux est coupé.

## Codes d'erreur propres au service

| `code` | HTTP | Sens |
|---|---|---|
| `project.name_taken` | 409 | nom déjà utilisé |
| `project.invalid_definition` | 422 | validation de la définition (liste d'erreurs avec chemin JSON) |
| `run.already_running` | 409 | un run est déjà en cours pour ce projet |
| `preview.failed` | 422 | requête refusée par la base (message sans valeurs de données) |
| `auth.forbidden` | 403 | rôle insuffisant |
