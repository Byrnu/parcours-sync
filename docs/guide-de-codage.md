# Guide de codage

> **En bref :** règles détaillées d'écriture du code, par langage. Les [lignes directrices](lignes-directrices.md) donnent le cadre (langue, tests, sécurité, revue) ; ce guide donne le **comment** : C#, JavaScript de l'interface, scripts, documentation. Les règles mécaniques sont appliquées par `.editorconfig` et le compilateur (avertissements = erreurs) ; le reste se vérifie en revue.

## 1. Principes

1. **Simple d'abord.** La solution la plus petite qui répond au besoin. Pas d'abstraction « au cas où ».
2. **Lisible avant astucieux.** Le code se lit plus souvent qu'il ne s'écrit.
3. **Explicite.** Pas de comportement caché : dépendances injectées, erreurs typées, valeurs par défaut documentées.
4. **Sûr par défaut.** Entrées validées, secrets protégés, rien de sensible dans les journaux.
5. **Testable.** Une logique qui demande un mock complexe est mal découpée.

## 2. C#

### 2.1 Mise en forme et nommage

| Élément | Règle | Exemple |
|---|---|---|
| Types, méthodes, propriétés, constantes | PascalCase | `RowHasher`, `ComputeHash` |
| Paramètres, variables locales | camelCase | `rowKey` |
| Champs privés | `_camelCase` | `_store` |
| Interfaces | préfixe `I` | `IRowSource` |
| Méthodes asynchrones | suffixe `Async` | `RunAsync` |
| Énumérations | singulier ; `[Flags]` au pluriel | `ChangeType` |
| Fichiers | un type principal par fichier, nom identique au type | `SyncRunner.cs` |

- Espaces de noms de portée fichier ; accolades toujours présentes ; `using` hors de l'espace de noms.
- Longueur : méthodes courtes (idéalement < 40 lignes), une idée par méthode ; classes de moins de ~300 lignes.
- `var` quand le type est évident à droite ; type explicite sinon.
- `record` (ou `record struct`) pour les modèles immuables ; `sealed` par défaut pour les classes non destinées à l'héritage ; `required`/`init` pour les propriétés obligatoires.

### 2.2 Types et valeurs nulles

- `Nullable` est activé : **ne jamais** utiliser `!` (opérateur de tolérance) sans commentaire justifiant.
- Ne pas retourner `null` pour « vide » : retourner une collection vide. Utiliser `T?` pour une absence réelle et la documenter.
- Valider les arguments publics au début (`ArgumentNullException.ThrowIfNull`, `ArgumentException.ThrowIfNullOrWhiteSpace`).
- Collections exposées en lecture seule (`IReadOnlyList<T>`) ; ne pas exposer `List<T>` modifiable.

### 2.3 Asynchrone

```csharp
// Bon : annulation propagée, pas de blocage, ConfigureAwait inutile (application, pas bibliothèque UI).
public async Task<RunResult> RunAsync(Project project, RunOptions options, CancellationToken cancellationToken)
{
    foreach (var set in project.Sets)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await ExecuteSetAsync(set, cancellationToken);
    }
    // ...
}
```

- `CancellationToken` : dernier paramètre de toute méthode asynchrone, transmis à tous les appels qui l'acceptent.
- Jamais `.Result`, `.Wait()`, `.GetAwaiter().GetResult()`, ni `async void` (sauf gestionnaires d'événements).
- `Task.Run` interdit pour « rendre asynchrone » du code CPU dans un service ; paralléliser explicitement et avec limite (`Parallel.ForEachAsync` + `MaxDegreeOfParallelism`).
- Flux de données volumineux : `IAsyncEnumerable<T>`, jamais une liste complète en mémoire.
- Ressources : `await using` / `using` pour tout `IDisposable`/`IAsyncDisposable`.

### 2.4 Erreurs

- **Exceptions pour l'inattendu**, **résultats typés pour l'attendu** (`ApiOutcome` : ligne rejetée, conflit…).
- Intercepter le plus précisément possible ; jamais `catch (Exception)` qui avale. Si on intercepte large (frontière d'un run), consigner et convertir en état d'échec, puis relancer ce qui est fatal.
- Les messages d'erreur sont en français, sans valeur de ligne, sans secret.
- `throw;` (et non `throw ex;`) pour relancer ; conserver l'exception interne en enveloppant.
- Exceptions d'application dédiées et peu nombreuses (`ProjectDefinitionException`, `FatalRunException`).

### 2.5 Injection de dépendances et configuration

- Constructeur uniquement ; dépendances `readonly`. Pas de `IServiceProvider` passé en paramètre (localisateur de services).
- Durées de vie : `Singleton` pour l'état partagé sans état utilisateur (verrous par projet, horloge), `Scoped` pour le contexte EF Core par run, `Transient` pour les services sans état.
- Configuration : classes d'options fortement typées, validées au démarrage (`ValidateDataAnnotations().ValidateOnStart()`). Jamais de lecture directe de `IConfiguration` dans la logique métier.
- Temps : `TimeProvider` injecté ; jamais `DateTime.Now`/`UtcNow` directement.

### 2.6 Journalisation

```csharp
// Bon : modèle structuré, aucune valeur de ligne.
_logger.LogInformation("Set {SetName} terminé : {New} nouvelles, {Changed} modifiées, {Failed} en erreur",
    set.Name, counters.New, counters.Changed, counters.Failed);

// Mauvais : interpolation (perd la structure) et donnée sensible.
_logger.LogInformation($"Ligne {row.Key} : {row.Email}");
```

- Niveaux : `Debug` (diagnostic), `Information` (jalons d'un run), `Warning` (anomalie récupérable), `Error` (échec d'une ligne/d'un set), `Critical` (arrêt du service).
- `LoggerMessage` (source generator) pour les messages fréquents du moteur.
- Jamais : valeurs de lignes, clés d'API, chaînes de connexion, jetons, requêtes SQL complètes.

### 2.7 EF Core et accès aux données

- `AsNoTracking()` pour toute lecture ; projections vers des DTO plutôt que des entités complètes.
- Écritures **groupées** (lots ≥ 500 lignes) ; transactions courtes ; pas de requête dans une boucle (N+1).
- Pas de SQL brut hors migrations. Aucune concaténation de chaînes pour construire une requête du magasin.
- Entités de persistance séparées des modèles de domaine ; conversion explicite aux frontières.
- Compatibilité SQLite/SQL Server : types portables, pas de fonctions propres à un fournisseur dans le modèle.

### 2.7 bis Lecture de la source de l'utilisateur

La requête d'un set est fournie par l'administrateur : elle est exécutée **telle quelle**, en lecture seule (transaction annulée), avec un délai maximal. L'analyseur de sécurité signale (CA2100) toute commande dont le texte n'est pas constant : l'unique endroit où cela se produit (`SqlServerRowSource`) porte une suppression **justifiée par un commentaire**. Aucune autre partie du code ne construit de texte de commande.

### 2.8 HTTP

- `IHttpClientFactory` uniquement (client nommé par cible) ; jamais `new HttpClient()`.
- Résilience par handlers (reprise, `Retry-After`, limiteur de débit) — pas de boucles de reprise écrites à la main dans le moteur.
- Délais explicites ; `HttpCompletionOption.ResponseHeadersRead` pour les réponses volumineuses.
- Valeurs de chemin encodées (`Uri.EscapeDataString`) ; l'hôte et le schéma sont figés par la configuration.

### 2.9 Sécurité du code

- Aucune désérialisation de types arbitraires ; `System.Text.Json` avec options explicites.
- Comparaison de secrets à temps constant (`CryptographicOperations.FixedTimeEquals`).
- Aléa de sécurité : `RandomNumberGenerator`, jamais `Random`.
- Pas de chemin de fichier construit à partir d'une entrée sans normalisation (`Path.GetFullPath` + vérification du dossier racine).

### 2.10 Commentaires et documentation XML

- En **français**. On commente le **pourquoi** (contrainte, choix, piège), pas le quoi.
- Résumé `<summary>` sur chaque type et membre. Utiliser `<param>` et `<returns>` pour les éléments du contrat qui demandent une précision et `<exception>` pour les exceptions volontaires. Documenter les paramètres positionnels des records dans le commentaire XML du type. Les contrats des migrations générées proviennent d’EF Core.
- `TODO` interdit sans référence à un item de suivi ; le code commenté se supprime.

```csharp
/// <summary>
/// Classe chaque ligne lue (nouvelle, modifiée, inchangée) en la comparant à l'état du dernier run réussi.
/// </summary>
/// <remarks>
/// L'état n'est jamais modifié ici : il ne l'est qu'après un succès de l'API, pour qu'un échec soit rejoué.
/// </remarks>
public sealed class ChangeDetector { /* ... */ }
```

## 3. JavaScript de l'interface (React sans build)

- **Modules ES natifs** (`import`/`export`), un composant par fichier, fichiers en `kebab-case.js`, composants en PascalCase.
- **Pas de JSX** : gabarits `htm` (``html`<div class="x">${…}</div>` ``). Pas de TypeScript ni de transpileur.
- Composants **fonctionnels** et hooks ; pas de classes. Effets (`useEffect`) avec nettoyage ; pas de `setState` dans un rendu.
- État : le plus local possible ; contexte React pour l'utilisateur/le thème seulement.
- Appels réseau **uniquement** via `api.js` (jeton CSRF, gestion des erreurs RFC 9457, 401 → reconnexion). Jamais de `fetch` dans un composant.
- **Interdits** : `dangerouslySetInnerHTML`, `innerHTML`, `eval`, `new Function`, `document.write`, URL absolue externe. (Vérifié par `scripts/security-check`.)
- Texte affiché : toujours via `i18n/fr.js` (clés stables), jamais de texte en dur dans les composants.
- Accessibilité : éléments sémantiques (`button`, `table`, `nav`), `aria-*` quand nécessaire, focus géré à l'ouverture/fermeture des dialogues, états annoncés (`aria-live`), jamais la couleur seule.
- CSS : variables CSS pour couleurs et espacements (`:root`), classes BEM-léger (`bloc__element--modificateur`), mode sombre via `prefers-color-scheme`, aucune dépendance de style externe.
- Style : 2 espaces, guillemets doubles, points-virgules, `const` par défaut, `===`, fonctions fléchées pour les rappels.
- Commentaires en français. L’en-tête du module décrit son rôle. Les fonctions documentent leur contrat en JSDoc, avec les paramètres, la valeur retournée et les erreurs lorsque ces renseignements aident l’appelant.

## 4. Scripts (PowerShell et sh)

- **Paire obligatoire** : tout script existe en `.ps1` et en `.sh`, avec le même comportement et les mêmes options (nommées de façon équivalente).
- En-tête : but, prérequis, options, code de sortie. Commentaires en français.
- **Idempotents** : relancer ne casse rien. **Échec explicite** : `Set-StrictMode`/`$ErrorActionPreference = 'Stop'` en PowerShell ; `set -eu` en sh.
- Entrées citées/échappées (`"$var"` en sh, paramètres typés en PowerShell) ; jamais d'`eval`/`Invoke-Expression` sur une entrée.
- Droits : vérifier explicitement l'exécution en administrateur/root quand c'est requis, et le dire clairement.
- sh : POSIX seulement (pas de bashismes), contrôlé par `shellcheck`. PowerShell : compatible 5.1 et 7, `[CmdletBinding()]`, verbes approuvés.
- Aucun secret en argument de ligne de commande (visible dans la liste des processus) : variable d'environnement ou fichier protégé.

## 5. Tests

- Nom : `Methode_Condition_Resultat` (ex. `Classify_UnchangedHash_ReturnsUnchanged`). Un test = un comportement.
- Disposition **Arrange / Act / Assert**, séparées par une ligne vide, sans commentaires superflus.
- Pas de logique conditionnelle ni de boucle dans un test ; données minimales et explicites ; constructeurs de test (`Builder`) pour les modèles volumineux.
- Faux : écrire de petits faux (`FakeRowSource`, faux serveur Parcours) plutôt que des mocks dynamiques lourds ; mocker uniquement aux frontières (horloge, réseau, base).
- Tests asynchrones : `await`, jamais de `Thread.Sleep` ; délais contrôlés par `FakeTimeProvider`.
- Aucune donnée réelle ; valeurs inventées clairement fictives.

## 6. Documentation (`.md`)

- Français, ton direct, phrases courtes. **TL;DR** en tête (« En bref : … »).
- Titres hiérarchiques sans saut ; tableaux pour les comparaisons ; blocs de code avec langage.
- **Aucune requête SQL d'exemple**, aucune donnée réelle, aucun nom de client.
- Un fait = un endroit : les autres documents font un lien.
- Mise à jour dans le **même changement** que le code qu'elle décrit.

## 7. Git et revue

- Commits : Conventional Commits, sujet à l'impératif court, en français ou en anglais de façon cohérente.
- Petits changements, un sujet chacun ; le diff est relu par l'auteur avant soumission.
- Revue : liste de contrôle des [lignes directrices](lignes-directrices.md#10-liste-de-contrôle-de-revue) ; un commentaire de revue explique le **pourquoi** et propose une alternative.

## 8. Cas particuliers assumés

Quand une règle doit être contournée : le faire de façon **locale**, avec un commentaire qui explique le pourquoi et (si c'est un avertissement d'analyse) la suppression ciblée (`[SuppressMessage]` avec `Justification`), jamais une désactivation globale.
