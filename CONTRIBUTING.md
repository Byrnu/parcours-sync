# Contribuer

Merci de votre intérêt. Ce projet est simple par choix : avant d'ajouter une dépendance ou une abstraction, demandez-vous si elle est nécessaire.

## Avant de commencer

1. Lisez l'[architecture](docs/architecture.md), les [lignes directrices](docs/lignes-directrices.md), le [guide de codage](docs/guide-de-codage.md) et les [patrons de conception](docs/patrons-de-conception.md).
2. Prérequis : **SDK .NET 10 uniquement** (voir [choix techniques](docs/choix-techniques.md)).
3. Construire et tester : `./scripts/build.ps1` (Windows) ou `./scripts/build.sh` (Linux).

## Règles

- Identifiants du code en **anglais** ; commentaires, documentation et interface en **français**.
- Tests pour tout changement de comportement ; avertissements = erreurs.
- Lancer `scripts/security-check` (`.ps1` ou `.sh`) avant de soumettre : il doit réussir.
- **Aucune donnée réelle** (élèves, clés, chaînes de connexion) dans le code, les tests, les journaux ou les tickets.
- Aucune requête SQL d'exemple dans la documentation ni dans les exemples : elles dépendent de chaque installation.
- Messages de commit : Conventional Commits (`feat:`, `fix:`, `docs:`…).
- Mettre à jour la documentation dans le même changement.

## Soumettre un changement

Ouvrez une demande de fusion décrivant le problème, la solution et la manière de la vérifier. La liste de contrôle de revue est dans les [lignes directrices](docs/lignes-directrices.md#10-liste-de-contrôle-de-revue).

## Licence

En contribuant, vous acceptez que votre contribution soit publiée sous licence [MIT](LICENSE).
