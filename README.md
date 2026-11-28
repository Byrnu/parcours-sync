# parcours-sync

> **En bref :** synchronise une base de données SQL Server (par exemple un système d'information scolaire comme JADE) vers Parcours (plateforme de gestion de la formation de Byrnu) au moyen de son API publique `/api/v1`. Deux formes : une **ligne de commande** (`parcours-sync`) et un **service** avec interface web (horaires CRON, historique des synchronisations, changements détectés ligne par ligne).

<p align="center"><img src="src/ParcoursSync.Service/wwwroot/img/parcours.svg" alt="Parcours" width="240"></p>

## Principe

Un **projet de synchronisation** relie une base source à une instance Parcours. Il contient :

- la connexion à la base source (SQL Server, lecture seule) ;
- la cible Parcours (URL et clé d'API) ;
- un **horaire CRON** ;
- une liste ordonnée de **sets**.

Un **set** est une requête SQL accompagnée d'un appel d'API. La **première colonne** de la requête est l'identifiant de la ligne. À chaque exécution (« run »), le moteur calcule l'empreinte (hash) de chaque ligne et la compare à celle du run précédent : seules les lignes **nouvelles** ou **modifiées** sont envoyées à Parcours. Les lignes **disparues** peuvent déclencher une suppression. Chaque set peut **arrêter la progression** du projet en cas d'erreur, ou continuer.

```
base source ──► set 1 ──► set 2 ──► set 3 …      (séquence, dans l'ordre)
                  │         │         │
              détecte les changements (hash)  ──►  appels API Parcours
                  │
              historique + changements consultables (CLI et interface web)
```

## Démarrage rapide

Prérequis de compilation : **le SDK .NET 10 uniquement** (voir [choix techniques](docs/choix-techniques.md)).

```powershell
# Windows
./scripts/build.ps1
```

```sh
# Linux
./scripts/build.sh
```

Le résultat est publié dans `publish/<plateforme>/` : un exécutable autonome (aucun runtime à installer).

| Besoin | Commande |
|---|---|
| Créer un projet de synchronisation vide | `parcours-sync init mon-projet.json` |
| Valider sa définition | `parcours-sync validate mon-projet.json` |
| Tester les connexions | `parcours-sync test-connection mon-projet.json` |
| Simuler un run (aucun appel d'écriture) | `parcours-sync run mon-projet.json --dry-run` |
| Exécuter | `parcours-sync run mon-projet.json` |
| Installer le service | `./scripts/install-service.ps1` ou `sudo ./scripts/install-service.sh` |

Le service écoute par défaut sur `http://127.0.0.1:5280` (voir [déploiement](docs/deploiement.md)).

## Documentation

| Document | Contenu |
|---|---|
| [Architecture](docs/architecture.md) | couches, composants, déroulement d'un run |
| [Modèle de données](docs/modele-de-donnees.md) | tables de l'état, des runs et des changements |
| [Format des sets](docs/format-des-sets.md) | définition d'un projet et de ses sets, détection des changements |
| [API Parcours](docs/api-parcours.md) | routes ciblées, ordre de dépendance, erreurs |
| [API interne du service](docs/api-interne.md) | routes JSON utilisées par l'interface web |
| [Écrans](docs/ecrans.md) | design de l'interface web |
| [Patrons de conception](docs/patrons-de-conception.md) | patrons à appliquer, et où |
| [Lignes directrices](docs/lignes-directrices.md) | conventions de code, tests, sécurité |
| [Guide de codage](docs/guide-de-codage.md) | règles détaillées : C#, JavaScript de l'interface, scripts, tests, documentation |
| [Choix techniques](docs/choix-techniques.md) | pourquoi ces technologies |
| [Entra ID](docs/entra.md) | sécuriser l'interface web (optionnel) |
| [Déploiement](docs/deploiement.md) | service Windows, systemd, Docker |
| [Sécurité](docs/securite.md) | modèle de menaces et bonnes pratiques |
| [Feuille de route](docs/feuille-de-route.md) | jalons et état d'avancement |

## Langue

Les identifiants du code source sont en anglais ; les commentaires, la documentation et l'interface sont en français.

## Licence et marque

Code sous licence [MIT](LICENSE). Le logo « Parcours » est une marque de Byrnu et n'est pas couvert par la licence MIT.
