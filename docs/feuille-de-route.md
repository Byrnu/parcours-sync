# Feuille de route

> **En bref.** Les jalons ci-dessous guident la livraison de Parcours Sync. Chaque jalon laisse la solution compilable, testée et documentée.

| # | Jalon | Contenu | Documents de référence | État |
|---|---|---|---|---|
| 0 | Dépôt et documentation | solution .NET 10, fichiers de base, logo, documentation complète | tous | ✔ fait |
| 1 | Domaine et empreintes | modèles (`Project`, `SyncSet`…), validation des définitions, sérialisation canonique, empreintes par colonne, `ChangeDetector` — **tests d'abord** | [format des sets](format-des-sets.md) | ✔ fait |
| 2 | Magasin d'état | `SyncDbContext`, entités, `StorageProviderFactory`, migrations SQLite **et** SQL Server, rétention ; tests sur les deux fournisseurs | [modèle de données](modele-de-donnees.md) | ✔ fait |
| 3 | Source et client Parcours | `SqlServerRowSource` (flux, transaction annulée), `ParcoursClient` + handlers (authentification, limiteur, reprise), `ApiOutcome`, `DryRunParcoursClient` ; tests avec faux serveur | [API Parcours](api-parcours.md) | ✔ fait |
| 4 | Moteur d'exécution | `SyncRunner`, exécuteurs ligne et lot, `stopOnError`, `onMissing`, verrou par projet, observateurs, annulation ; tests d'intégration | [architecture](architecture.md), [patrons](patrons-de-conception.md) | ✔ fait |
| 5 | CLI | `init`, `validate`, `test-connection`, `run`, `runs`, `export`, `import`, codes de sortie | [déploiement §6](deploiement.md) | ✔ fait |
| 6 | Service | planificateur CRON, API interne, flux SSE, Entra optionnel, protection CSRF, en-têtes de sécurité, sondes de santé | [API interne](api-interne.md), [Entra](entra.md) | ✔ fait |
| 7 | Interface web | React sans build, 9 écrans, logo, accessibilité, aide intégrée | [écrans](ecrans.md) | ✔ fait |
| 8 | Scripts, conteneur, CI | `build` et `install-service`/`uninstall-service` (ps1 + sh), `Dockerfile`, CI Windows + Ubuntu, Dependabot | [déploiement](deploiement.md) | ✔ fait |
| 9 | Vérification finale | preuve « SDK seul », bout en bout avec base source et faux Parcours, captures d'écran, revue de sécurité | [choix techniques](choix-techniques.md) | ✔ fait |

## Compatibilité avec l’API de Parcours

Vérifier la disponibilité de ces routes dans l’OpenAPI de l’instance cible avant de configurer les sets correspondants.

| Famille | Route |
|---|---|
| Membres de groupe | `/groups/{…}/members/{…}` |
| Résultats | `/frequentations/{…}/competencies/{…}/result` |

Détails dans [API Parcours §4](api-parcours.md#4-routes-complémentaires-de-parcours).

## Critères de fin d'un jalon

1. Les tests du jalon passent sous Windows et Linux ; avertissements = erreurs.
2. La documentation concernée est à jour (y compris `ecrans.md` si l'interface change).
3. Aucune donnée sensible dans les journaux ni dans les fixtures.
4. Les lignes directrices et la liste de contrôle de revue sont respectées.

## Validation de la première livraison

- Windows et Linux, tests exécutés sur SQLite et SQL Server. Le rapport Cobertura vérifie la couverture des lignes pour le moteur et le magasin, la CLI, le service et les deux assemblages de migrations.
- Deux parcours bout en bout utilisent une source SQL Server et une cible HTTP de test. Le premier passe par la CLI. Le second passe par le service et confirme l'historique affiché dans l'interface.
- Les publications autonomes démarrent sous Windows et sous Linux. Les sondes, l'interface et l'aide embarquée sont accessibles.
