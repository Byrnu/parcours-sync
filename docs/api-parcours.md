# API Parcours ciblée

> **En bref :** parcours-sync appelle l'API publique `/api/v1` de Parcours (clé Bearer, `PUT` idempotents, erreurs RFC 9457). Ce document résume ce que le moteur doit connaître ; la référence complète est celle de Parcours (`/api/v1/openapi.json`).

## 1. Authentification

- En-tête `Authorization: Bearer csf_…` (jamais dans l'URL).
- La clé est créée par un administrateur Parcours (Gestion › Système › Clés d'API) avec des **portées** (`domaine:read` / `domaine:write`), une **source** (libellé du système externe qui isole les identifiants externes) et une expiration.
- Domaines : `initialization`, `organization`, `locations`, `calendars`, `programs`, `people`, `planning`, `presences`. Les droits effectifs = ceux du propriétaire de la clé ∩ portées de la clé.
- L'API doit être activée côté serveur (`PublicApi:Enabled`) ; sinon tout `/api/v1/*` répond 404.

## 2. Conventions

| Sujet | Règle |
|---|---|
| Format | JSON camelCase ; dates `AAAA-MM-JJ` ; heures `HH:mm` |
| Écriture | `PUT` idempotent : 201 + `Location` à la création, 200 au rejeu ou à la mise à jour, 204 pour les suppressions |
| Remplacement | un `PUT` remplace la ressource : un champ facultatif absent est effacé (exceptions documentées : groupes, fréquentations, planification individuelle, où un champ omis est conservé) |
| Identifiants | `externalId` (200 caractères max ; 192 pour les personnes) ou `code` selon la ressource, unique par **source** |
| Débit | 600 requêtes/minute par clé ; au-delà 429 + `Retry-After` |
| Erreurs | `application/problem+json` avec un `code` stable (ex. `dependency.missing`, `frequentation.duplicate_active`) ; certains 403 ont un corps vide |
| Pagination | curseur (`limit` ≤ 500, `cursor`), **seulement** pour sites, locaux, équipements, programmes |
| Lecture | pas de liste pour élèves, enseignants, fréquentations, groupes, présences : d'où la détection de changement côté parcours-sync |

## 3. Ordre de synchronisation recommandé

L'ordre des sets d'un projet doit respecter les dépendances (une référence absente donne 422 `dependency.missing`).

| # | Ressource | Route | Remarque |
|---|---|---|---|
| 1 | Sites | `PUT /sites/{code}` | `DELETE` = archivage |
| 2 | Locaux | `PUT /sites/{siteCode}/rooms/{code}` | |
| 3 | Équipements | `PUT /resources/{externalId}` | `roomCodes` = `siteCode/roomCode` |
| 4 | Calendriers | `PUT /calendars/{externalId}` | |
| 5 | Modèles d'horaire | `PUT /schedule-patterns/{externalId}` | |
| 6 | Programmes | `PUT /programs/{code}/availability`, `/sites`, … | le catalogue vient d'ailleurs : l'API ne crée pas de programme |
| 7 | Enseignants | `PUT /teachers/{externalId}` | `archived` dans le corps ; pas de `DELETE` |
| 8 | Affectations | `PUT /teachers/{externalId}/assignments` | remplace la liste |
| 9 | Élèves | `PUT /students/{externalId}` | pas d'archivage ; courriel requis |
| 10 | Fréquentations | `PUT /frequentations/{externalId}` | élève + programme + site + date de début ; fin = `endDate` |
| 11 | Groupes | `PUT /groups/{externalId}` | programme, site, calendrier, début requis à la création |
| 12 | Planification individuelle | `PUT /frequentations/{externalId}/individual-planning` | |
| 13 | Présences | `PUT /presences` (**lot**, ≤ 1 000) | clé naturelle : fréquentation + compétence + période + date |

## 4. Routes complémentaires de Parcours

Vérifier dans l’OpenAPI de l’instance cible que les routes suivantes sont disponibles avant d’activer les sets correspondants.

| Famille | Route | Notes |
|---|---|---|
| Membres de groupe | `PUT/GET/DELETE /groups/{groupExternalId}/members/{frequentationExternalId}` | portée `planning` ; rejeu = 200 ; refus : `group.archived`, `group_membership.program_mismatch`, `group_membership.individual_student`, `dependency.missing` |
| Résultats | `PUT/GET /frequentations/{externalId}/competencies/{number}/result` | portée `people` ; corps `status` (`success`, `failed`, `equivalence`, `retake`, `in_progress`), `obtainedOn`, `serviceType`, heures ; la compétence est désignée par son **numéro** |

Le moteur est générique : un set appelle n'importe quelle route ; aucune connaissance de ces routes n'est codée en dur.

## 5. Correspondance des codes d'erreur vers les états de ligne

| Réponse | État |
|---|---|
| 200, 201, 204 | succès |
| 400, 409, 413 (ligne seule), 422 | ligne `failed` (le `code` est conservé) |
| 401, 403 | erreur **fatale** du run |
| 404 | erreur de ligne si l'API est active ; fatale si la description OpenAPI est aussi introuvable |
| 429 | reprise après `Retry-After`, puis ligne `failed` |
| 5xx, délai, réseau | reprises, puis ligne `failed` |

Le limiteur compte chaque tentative. Les requêtes `POST` et `PATCH` ne font pas l'objet d'une reprise HTTP automatique, car elles peuvent avoir été appliquées avant la perte de la réponse. L'historique conserve un code d'erreur et un message local sans copier le détail fourni par le serveur.

## 6. Bonnes pratiques d'intégration

- Une clé d'API **par système externe** (même « source »), avec uniquement les portées nécessaires.
- Prévoir la **rotation** de la clé (expiration max. 365 jours) : alerter avant l'échéance.
- Premier chargement : exécuter d'abord `run --dry-run`, puis un run réel hors des heures de pointe (le plafond de 600 requêtes/minute rend les gros volumes lents mais sûrs).
- Ne jamais pointer un projet de test vers la production.
