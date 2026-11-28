# Lignes directrices

> **En bref :** conventions à suivre pour tout code du dépôt. Les règles mécaniques sont appliquées par `.editorconfig` et le compilateur (avertissements = erreurs) ; le reste est vérifié en revue. Le détail par langage (C#, JavaScript, scripts, tests, documentation) est dans le [guide de codage](guide-de-codage.md).

## 1. Langue

- **Identifiants du code (classes, méthodes, variables, fichiers) : anglais.**
- **Commentaires, documentation (`.md`), messages destinés à l'utilisateur (interface, CLI, journaux) : français.**
- Les noms de champs de l'API Parcours et les `code` d'erreur restent tels que publiés (anglais).

## 2. C# et .NET

- Cible `net10.0`, `Nullable` activé, `TreatWarningsAsErrors`, analyseurs .NET au niveau `latest-recommended`.
- Espaces de noms de portée fichier ; un type principal par fichier ; `record` pour les modèles immuables.
- Asynchrone de bout en bout : `async`/`await`, `CancellationToken` en dernier paramètre de toute méthode asynchrone, jamais `.Result`/`.Wait()`.
- Injection de dépendances par constructeur ; pas de service localisateur ; pas d'état statique mutable.
- Temps : `TimeProvider` (jamais `DateTime.Now`/`UtcNow` directement).
- Journalisation : modèles de messages structurés (`LogInformation("Set {SetName} terminé", name)`), jamais d'interpolation de chaîne, jamais de donnée sensible.
- Exceptions : pour l'inattendu seulement ; le flux normal passe par des résultats typés (`ApiOutcome`).
- `HttpClient` : via `IHttpClientFactory` uniquement.
- EF Core : `AsNoTracking` en lecture ; requêtes paginées ; transactions courtes ; pas de SQL brut hors migrations.
- Pas de `#pragma warning disable` sans commentaire justifiant et référence.

## 3. Commentaires

Commenter le **pourquoi** (contrainte, choix, piège), en français, pas le *quoi*. Les types et membres publics ont un résumé XML (`<summary>`). Un commentaire qui répète le code se supprime.

## 4. Structure et nommage

- Dossiers = couches décrites dans [l'architecture](architecture.md).
- Interfaces préfixées `I`, suffixes parlants (`…Executor`, `…Source`, `…Store`, `…Observer`).
- Champs privés `_camelCase` ; constantes en PascalCase ; méthodes asynchrones suffixées `Async`.

## 5. Tests

- **xUnit**, un projet `ParcoursSync.Tests`. Convention de nom : `Methode_Condition_Resultat`.
- Pyramide : beaucoup de tests unitaires (hash, détection de changement, rendu de requête, machine d'états), tests d'intégration du moteur avec un faux serveur Parcours (`WebApplication` minimale) et le magasin sur **SQLite et SQL Server**, tests d'API du service (`WebApplicationFactory`).
- **Tests d'abord** pour la logique du moteur (empreintes, classement, `stopOnError`, reprise).
- Déterministes : pas de réseau externe, pas d'horloge réelle, pas d'ordre implicite.
- Les tests SQL Server sont marqués (`[Trait("Category","SqlServer")]`) et exécutés quand `PARCOURS_SYNC_TEST_SQLSERVER` est défini (conteneur Docker en local, service en CI).
- Les données de test sont fabriquées dans le test ; aucune donnée réelle d'élève, jamais.
- Critère de livraison : **100 % de couverture de lignes du backend**. Mesurer séparément le moteur et le magasin (`Core`), le service ASP.NET et la CLI. Le rapport affiche aussi la couverture des branches.

## 6. Sécurité (obligatoire)

- Aucune donnée de ligne, clé d'API, chaîne de connexion ni jeton dans les journaux, exceptions affichées ou messages d'erreur de l'interface.
- Secrets : variables d'environnement ou stockage chiffré (Data Protection) ; jamais en clair dans le dépôt ni dans le magasin.
- Entrées validées à la frontière (définitions de projet, paramètres d'API) ; chemins de requête construits **uniquement** par substitution encodée.
- Compte source en lecture seule ; transaction de lecture annulée.
- Interface : CSP stricte, antiforgery, aucun contenu injecté en HTML brut (React échappe par défaut ; interdire `dangerouslySetInnerHTML`).
- Dépendances : versions figées (`Directory.Packages.props`), mises à jour via Dependabot, licences vérifiées (MIT/Apache/BSD seulement).
- Avant toute fusion : `scripts/security-check` (dépendances vulnérables, secrets, interface) doit passer ; voir [sécurité](securite.md#validation-de-sécurité-automatisée).

## 7. Performance

- Lecture de la source en **flux** ; écritures du magasin **groupées** par lots (≥ 500 lignes).
- Un seul `HttpClient` par projet cible ; respect de `Retry-After` ; plafond de débit client inférieur à la limite serveur.
- Pas de requête N+1 sur le magasin : le classement lit `RowStates` par plages de clés.

## 8. Documentation à tenir à jour

Toute modification de comportement met à jour, **dans le même changement** : le document concerné de `docs/`, le `README` si une commande change, et l'interface si un champ est ajouté (`ecrans.md`).

## 9. Versionnement et changements

- SemVer. Format du projet (`version` du document JSON) et schéma du magasin versionnés séparément ; migrations **toujours** vers l'avant.
- Messages de commit : Conventional Commits (`feat:`, `fix:`, `docs:`, `refactor:`, `test:`, `chore:`).
- Une modification = un sujet ; relire le diff avant de soumettre.

## 10. Liste de contrôle de revue

- [ ] Le comportement est couvert par des tests (cas nominal, erreur, annulation).
- [ ] Aucune donnée sensible dans les journaux ni les messages.
- [ ] `CancellationToken` propagé ; pas de blocage synchrone.
- [ ] Pas de logique de synchronisation dans un hôte.
- [ ] Documentation mise à jour.
- [ ] Fonctionne sous Windows **et** Linux (séparateurs de chemin, casse des noms de fichiers, fins de ligne).
