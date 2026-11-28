# Format d'un projet et de ses sets

> **En bref :** un projet est un document JSON. Chaque set contient une requête (fournie par l'administrateur de la base), un appel d'API et deux options : `stopOnError` et `onMissing`. La première colonne de la requête identifie la ligne ; tout le reste découle de là. Ce document décrit le **format** ; il ne contient volontairement aucune requête d'exemple.

## 1. Document de projet

| Champ | Type | Obligatoire | Description |
|---|---|---|---|
| `version` | entier | oui | version du schéma de ce format (actuellement `1`) |
| `name` | texte | oui | nom unique du projet |
| `enabled` | booléen | non (`true`) | un projet désactivé n'est jamais déclenché par l'horaire |
| `schedule.cron` | texte | non | expression CRON à 5 ou 6 champs ; absent = déclenchement manuel seulement |
| `schedule.timeZone` | texte | non (`UTC`) | identifiant IANA (ex. `America/Toronto`) |
| `source.connectionString` | texte | oui | connexion SQL Server (compte **lecture seule**) ; accepte `${VARIABLE}` |
| `source.commandTimeoutSeconds` | entier | non (`300`) | délai maximal d'une requête |
| `target.baseUrl` | texte | oui | URL de l'instance Parcours (HTTPS) |
| `target.apiKey` | texte | oui | clé d'API `csf_…` ; accepte `${VARIABLE}` |
| `target.requestsPerMinute` | entier | non (`500`) | plafond client (la limite serveur est de 600) |
| `sets` | liste | oui | sets, **exécutés dans l'ordre** |

Les valeurs `${VARIABLE}` sont résolues depuis l'environnement au moment du run ; ainsi le fichier peut être versionné sans secret. Dans l'interface web, les secrets saisis sont chiffrés (voir [sécurité](securite.md)).

## 2. Set

| Champ | Type | Défaut | Description |
|---|---|---|---|
| `id` | guid | attribué à l'enregistrement | identifiant stable (l'état de synchronisation y est rattaché) |
| `name` | texte | — | nom unique dans le projet |
| `enabled` | booléen | `true` | un set désactivé est ignoré (et n'arrête rien) |
| `sql` | texte | — | requête de lecture ; **première colonne = identifiant de la ligne** |
| `mode` | `row` \| `batch` | `row` | un appel par ligne, ou lots (voir §4) |
| `request.method` | texte | `PUT` | verbe HTTP |
| `request.path` | texte | — | chemin avec `{colonne}`, ex. `/api/v1/<ressource>/{id}` |
| `request.bodyExclude` | liste | `[]` | colonnes à ne pas inclure dans le corps |
| `request.jsonColumns` | liste | `[]` | colonnes de texte à lire comme du JSON, par exemple les tableaux de périodes d'un horaire |
| `request.nullHandling` | `omit` \| `null` | `omit` | `NULL` omis du corps, ou envoyé comme `null` |
| `request.idInBody` | booléen | `false` | inclure la 1re colonne dans le corps |
| `batch.size` | entier | `500` | lignes par appel (max 1 000 pour les présences) |
| `batch.itemsProperty` | texte | `items` | propriété du corps qui reçoit le tableau |
| `onMissing` | `ignore` \| `delete` | `ignore` | que faire d'une ligne qui n'existe plus dans la source |
| `deleteRequest.method` / `.path` | texte | `DELETE` / — | requête de suppression (obligatoire si `onMissing = delete`) |
| `stopOnError` | booléen | `true` | voir §5 |
| `storeValues` | booléen | `false` | conserver avant/après dans l'historique (données personnelles : à éviter) |

### Règles de la requête

1. **Première colonne = identifiant de la ligne.** Texte stable et unique dans le set. Un doublon est une erreur de set (`duplicate_key`) : le set échoue avant tout appel.
2. Les **alias de colonnes** doivent correspondre aux noms des champs de l'API Parcours (le corps JSON est construit à partir des noms de colonnes tels quels).
3. Types convertis automatiquement : date → `AAAA-MM-JJ` ; heure → `HH:mm` ; date-heure → ISO 8601 ; booléen → `true`/`false` ; nombre → nombre JSON (point décimal) ; guid → texte minuscule ; binaire → base64.
4. La requête est exécutée en **lecture seule** : le moteur ouvre une transaction qu'il **annule** après la lecture. Il faut malgré tout utiliser un compte SQL limité en lecture.
5. Les lignes sont lues **en flux** (pas de chargement complet en mémoire).
6. Un ordre déterministe n'est pas requis, mais les lots sont formés selon l'ordre de lecture.

### Placeholders de chemin

`{nomColonne}` est remplacé par la valeur de la colonne, **encodée pour une URL**. Une colonne `NULL` dans le chemin est une erreur de ligne (`path_null`). Un placeholder inconnu est refusé à la validation (`validate`).

## 3. Détection des changements

Pour chaque ligne lue :

1. **Sérialisation canonique** : pour chaque colonne, dans l'ordre de la requête, `nom \0 type \0 valeur`, avec une valeur normalisée (texte Unicode NFC, nombres et dates en culture invariante, `NULL` explicite). Aucune normalisation des espaces : un espace ajouté est un changement.
2. **Empreinte par colonne** = SHA-256 de cette sérialisation ; **empreinte de la ligne** = SHA-256 de la suite des empreintes de colonnes (et du nombre de colonnes).
3. Comparaison avec `RowStates` :

| Cas | Classement | Appel API ? |
|---|---|---|
| clé inconnue | `new` | oui |
| clé connue, empreinte différente | `changed` (les colonnes qui diffèrent sont listées) | oui |
| clé connue, empreinte identique | `unchanged` | non |
| clé connue au run précédent, absente maintenant | `removed` | seulement si `onMissing = delete` |
| appel en échec | `failed` | l'état n'est **pas** mis à jour : la ligne sera rejouée |

4. Si la **liste des noms de colonnes** change (empreinte de forme différente), toutes les lignes sont `changed` une seule fois (sans détail par colonne).
5. **Resynchronisation complète** (`--full` ou bouton) : toutes les lignes sont traitées comme `changed`.
6. L'état n'est écrit qu'**après un succès** de l'API. Un run interrompu ne perd donc rien.

> Conséquence : une colonne dont la valeur change seule (ex. horodatage de dernière modification) déclenche un appel. Ne sélectionnez que les colonnes utiles à Parcours.

## 4. Mode lot (`batch`)

Pour les ressources qui acceptent un tableau (ex. les présences : `{ "items": [ … ] }`, 1 000 lignes au plus) :

- Les lignes `new`/`changed` sont groupées par `batch.size` ; le corps est `{ "<itemsProperty>": [ {ligne}, … ] }`.
- La réponse contient un résultat **par ligne**. L'API des présences utilise `results` et donne pour chaque item son `index` et son `outcome` (`created`, `updated`, `unchanged` ou `rejected`). Une ligne `rejected` devient `failed` et peut être rejouée sans annuler les succès du même lot.
- Une erreur HTTP sur tout le lot (413, 5xx) marque toutes ses lignes `failed`.
- `onMissing = delete` n'est pas disponible en mode lot.

## 5. Gestion des erreurs et `stopOnError`

| Situation | Comportement |
|---|---|
| Erreur de ligne (4xx sauf 401/403/429, rejet de lot) | la ligne est `failed` et consignée |
| `stopOnError = true` | **à la première erreur de ligne** le set s'arrête ; les sets suivants sont `skipped`; le run est `failed` |
| `stopOnError = false` | l'erreur est consignée, le set continue, les sets suivants s'exécutent ; le run est `partial` |
| 429 | attente de `Retry-After`, puis reprise (3 essais), sinon erreur de ligne |
| 5xx / délai | 3 essais avec attente exponentielle, sinon erreur de ligne |
| 401, 403, API désactivée (404 sur `/api/v1`) | **erreur fatale** : le run s'arrête quelle que soit l'option |
| Base source injoignable | erreur fatale : le run s'arrête |
| Requête invalide ou lecture incomplète | erreur de set ; suit `stopOnError` |

## 6. Exemple de squelette (sans requête)

```json
{
  "version": 1,
  "name": "mon-projet",
  "schedule": { "cron": "0 2 * * *", "timeZone": "America/Toronto" },
  "source": { "connectionString": "${SOURCE_CONNECTION}" },
  "target": { "baseUrl": "https://parcours.exemple.org", "apiKey": "${PARCOURS_API_KEY}" },
  "sets": [
    {
      "name": "mon-set",
      "sql": "<requête de lecture : 1re colonne = identifiant>",
      "request": { "method": "PUT", "path": "/api/v1/<ressource>/{id}" },
      "onMissing": "ignore",
      "stopOnError": true
    }
  ]
}
```

Les requêtes elles-mêmes appartiennent à chaque installation (elles dépendent du schéma de la base source) ; l'interface web et la commande `validate` aident à les vérifier (aperçu des premières lignes, colonnes détectées, placeholders résolus).
