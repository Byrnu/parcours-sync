# Design des écrans

> **En bref :** une application monopage en React, **sans étape de build** (modules ES natifs, gabarits `htm`), qui consomme l'[API interne](api-interne.md). Neuf écrans, un gabarit commun, navigation par URL (`#/…`). Les maquettes ci-dessous sont normatives pour la structure et les états ; le style visuel reste simple et sobre.

## 1. Principes

- **Sobre et lisible** : l'outil sert des administrateurs, pas le grand public. Peu de couleurs, forte hiérarchie, tableaux denses mais aérés.
- **Couleur de marque** : bleu Parcours `#3460a8` (accent, liens, boutons principaux) ; texte `#231f20` ; fonds neutres. États : succès vert, avertissement ambre, erreur rouge — **toujours doublés d'une icône ou d'un libellé** (jamais la couleur seule).
- **Accessibilité** (WCAG 2.2 AA visé) : navigation au clavier complète, focus visible, rôles ARIA sur les tableaux/onglets/dialogues, contraste ≥ 4,5:1, `prefers-reduced-motion` respecté, mode sombre via `prefers-color-scheme`.
- **Adaptatif** : lisible dès 360 px (tableaux défilables horizontalement dans leur conteneur, pas dans la page).
- **Données sensibles** : l'interface n'affiche que clés, compteurs, noms de colonnes et messages d'erreur ; jamais de valeurs de lignes, sauf l'aperçu explicite d'un set (25, 100, 250 lignes ou toutes, plafonnées à 20 000, non conservées) et l'option `storeValues`.
- **Français** par défaut ; tous les textes passent par `i18n/fr.js` (clés stables) pour permettre une traduction.
- **Aucune ressource externe** : ni police, ni script, ni icône servis par un tiers (CSP stricte, fonctionnement hors ligne).

## 2. Structure technique du front

```
wwwroot/
  index.html            point d'entrée : <div id="root">, charge js/app.js (type="module")
  img/parcours.svg      logo
  css/app.css           variables CSS (couleurs, espacements), composants
  lib/                  react, react-dom (UMD 18.3.1), htm (versions figées, licences et sommes de contrôle incluses) ; exposent les globales `React`, `ReactDOM`, `htm`
  js/
    app.js              montage de React, routeur par hash, contexte global
    api.js              client fetch (jeton CSRF, erreurs RFC 9457, 401 → reconnexion)
    i18n/fr.js          textes
    hooks/              useApi, useSse, useInterval, useLocalStorage
    components/         Layout, Table, Badge, Tabs, Dialog, Toast, Field, EmptyState, Spinner…
    pages/              ProjectsPage, ProjectEditPage, RunsPage, RunDetailPage, SettingsPage…
```

- Gabarits : ``html`<div class="x">${…}</div>` `` (`htm` lié à `React.createElement`). Pas de JSX, pas de Babel.
- État : hooks React (`useState`, `useReducer`, contexte). Aucune bibliothèque d'état.
- Routes (hash) : `#/projets`, `#/projets/nouveau`, `#/projets/:id`, `#/projets/:id/sets/:setId`, `#/executions`, `#/executions/:runId`, `#/executions/:runId/sets/:setRunId`, `#/parametres`.

## 3. Gabarit commun

```
┌──────────────────────────────────────────────────────────────────────────┐
│ [logo Parcours]  Sync    Projets   Exécutions   Paramètres     ● Marie D.│
├──────────────────────────────────────────────────────────────────────────┤
│ ⚠ Authentification désactivée : l'interface n'est accessible que depuis   │
│   cette machine.                                  [Comment la sécuriser ?]│
├──────────────────────────────────────────────────────────────────────────┤
│  (contenu de la page)                                                    │
└──────────────────────────────────────────────────────────────────────────┘
```

- En-tête : logo (lien vers Projets), navigation principale, utilisateur (si Entra) avec menu « Déconnexion ».
- En haut à droite, les icônes Clair, Sombre et Système sélectionnent le thème. Le choix par défaut suit le système. Le navigateur conserve la préférence locale.
- Chaque écran utilise le bandeau titre et le fil d’Ariane communs. Les commandes principales sont pleines, les actions secondaires teintées et les états affichés en puces libellées.
- Bandeau d'avertissement visible tant que l'authentification est désactivée (lien vers `docs/entra.md` rendu dans l'aide).
- Notifications (toasts) en bas à droite, annoncées (`aria-live="polite"`).

## 4. Écran 1 — Projets (`#/projets`)

```
Projets                                              [ + Nouveau ] [ Importer ]
┌─────────────────────────────────────────────────────────────────────────────┐
│ Nom            Horaire           Dernier run          Prochain run     État │
├─────────────────────────────────────────────────────────────────────────────┤
│ ● centre-nord  0 2 * * *  (Toronto) ✔ Réussi 02:04    demain 02:00    ▶ ⋯   │
│                                      3 214 lues · 12 modifiées · 0 erreur   │
│ ● centre-sud   0 3 * * 1-5          ◐ Partiel 03:07   lundi 03:00     ▶ ⋯   │
│                                      8 902 lues · 40 modifiées · 3 erreurs  │
│ ○ essai        —  (manuel)          — jamais exécuté  —               ▶ ⋯   │
└─────────────────────────────────────────────────────────────────────────────┘
```

- Pastille `●` activé / `○` désactivé. État du dernier run : badge (icône + texte).
- `▶` : « Exécuter maintenant » (dialogue : *complet ?* *simulation ?*). `⋯` : Modifier, Dupliquer, Exporter, Activer/Désactiver, Supprimer.
- **Vide** : « Aucun projet. Créez-en un ou importez un fichier. » + bouton.
- Un run en cours affiche une barre de progression et un lien « Suivre ».

## 5. Écran 2 — Édition d'un projet (`#/projets/:id`)

Onglets : **Général · Source · Parcours · Sets**. Les flèches permettent de naviguer entre eux au clavier. Le paramètre `tab` du hash conserve l’onglet dans un lien direct.

```
‹ Projets / centre-nord                      [ Annuler ]  [ Enregistrer ]
 Général | Source | Parcours | Sets
┌─────────────────────────────────────────────────────────────────────────────┐
│ Nom *            [ centre-nord                                   ]          │
│ Activé           [x]                                                        │
│ Horaire (CRON)   [ 0 2 * * *        ]  Fuseau [ America/Toronto ▾ ]        │
│                  → Prochains déclenchements : demain 02:00 · jeu. 02:00 …   │
└─────────────────────────────────────────────────────────────────────────────┘
```

- **Général** : nom, activé, CRON (avec aperçu des 3 prochains déclenchements calculés par le serveur), fuseau.
- **Source** : chaîne de connexion SQL Server (champ masqué ; « Remplacer » pour modifier), délai de requête, bouton **Tester la connexion** (résultat à côté : ✔ connecté en 120 ms / ✖ message).
- **Parcours** : URL de base, clé d'API (masquée), plafond de requêtes/minute, bouton **Tester la connexion** (vérifie l'authentification et l'activation de l'API).
- **Sets** : liste ordonnée avec glisser-déposer (et boutons ↑ ↓ pour le clavier).

```
 Sets                                                            [ + Ajouter ]
┌────┬──────────────────┬─────────────────────────┬──────┬──────────┬─────────┐
│ #  │ Nom              │ Appel                   │ Mode │ En erreur│ Absente │
├────┼──────────────────┼─────────────────────────┼──────┼──────────┼─────────┤
│ 1  │ sites            │ PUT /api/v1/sites/{id}  │ ligne│ ⛔ arrêter│ ignorer │
│ 2  │ eleves           │ PUT /api/v1/students/…  │ ligne│ ⛔ arrêter│ ignorer │
│ 3  │ presences        │ PUT /api/v1/presences   │ lot  │ ↪ continuer│ —      │
└────┴──────────────────┴─────────────────────────┴──────┴──────────┴─────────┘
```

- Les noms ci-dessus sont des exemples d'affichage, pas de requêtes.
- Modifications non enregistrées : confirmation à la sortie.
- Validation côté serveur : les erreurs s'affichent sous le champ concerné (chemin JSON → champ).

## 6. Écran 3 — Édition d'un set (`#/projets/:id/sets/:setId`)

```
‹ centre-nord / Sets / eleves                       [ Annuler ] [ Enregistrer ]
┌── Requête ─────────────────────────────────────────────────────────────────┐
│ ┌─────────────────────────────────────────────────────────────────────┐   │
│ │ (zone de texte monospace, numéros de ligne, redimensionnable)        │   │
│ └─────────────────────────────────────────────────────────────────────┘   │
│ La 1re colonne est l'identifiant de la ligne. Lignes [25 ▾] [ ▶ Aperçu ]    │
├── Aperçu ──────────────────────────────────────────────────────────────────┤
│ Colonnes détectées : id (texte) · email (texte) · startDate (date) …       │
│ ┌ id ┬ email ┬ startDate ┐   Chemin résolu pour la 1re ligne :              │
│ │ …  │ …     │ …         │   PUT /api/v1/students/…                         │
│ └────┴───────┴───────────┘   ⚠ Ces valeurs ne sont pas enregistrées.        │
├── Appel d'API ─────────────────────────────────────────────────────────────┤
│ Méthode [PUT ▾]  Chemin [ /api/v1/students/{id}                        ]    │
│ Colonnes exclues du corps [ ]   Valeurs nulles (•) omises ( ) envoyées      │
│ Colonnes de texte à interpréter comme du JSON [ ]                         │
│ Mode (•) une ligne par appel   ( ) lots de [ 500 ]  propriété [ items ]     │
├── Comportement ────────────────────────────────────────────────────────────┤
│ En cas d'erreur   (•) Arrêter le projet (les sets suivants sont ignorés)    │
│                   ( ) Continuer avec le set suivant                         │
│ Ligne disparue    (•) Ignorer  ( ) Supprimer via [ DELETE ] [ chemin ]      │
│ [ ] Conserver les valeurs avant/après dans l'historique  ⚠ données perso.   │
└────────────────────────────────────────────────────────────────────────────┘
```

- **Appliquer au projet** ramène à l’onglet Sets. Le bouton **Enregistrer** du projet conserve ensuite les modifications. En quittant un set modifié, l’interface demande confirmation.
- L'aperçu appelle `POST …/preview` ; l'éditeur signale : colonne placeholder introuvable, doublons de clé dans l'aperçu, 1re colonne nulle.
- **Lignes à lire** : 25, 100, 250 ou Toutes (boutons segmentés ; plafond serveur de 20 000 lignes). Un avis signale que d'autres lignes existent au-delà de la limite choisie ou du plafond. Les lignes lues sont **paginées à l'écran par 25** (première / précédente / saisie directe de la page / suivante / dernière). Changer de page, rechercher ou trier ne relit pas la source ; modifier le set invalide l'aperçu affiché.

### Onglet **Aperçu** du projet (`#/projets/:id?tab=preview&set=:setId&limit=25|100|250|0`)

```
[ Général ] [ Source ] [ Parcours ] [ Sets ] [ Aperçu ]
┌ Sets ───────┐  Élèves                                          Modifier le set
│ 1 Centres   │  PUT /api/v1/students/{id}
│ 2 Locaux    │  Lignes à lire  [ 25 | 100 | 250 | Toutes ]  [ Relire ]
│▶3 Élèves    │  1 200 lignes lues · 5 colonnes · 12 ms · 120 correspondent à la recherche
│ 4 …         │  Rechercher dans les lignes lues [ bruno            ]
└─────────────┘  ┌ # ┬ id ↕ ┬ firstName ↕ ┬ lastName ▼ ┬ … ┐   (en-tête fixe, tri par colonne)
                 └───┴──────┴─────────────┴────────────┴───┘
                 1–25 sur 120   « [Précédent]  Page [3] / 5  [Suivant] »
```

- Choisir un set (liste de gauche, flèches haut/bas au clavier) lance la lecture avec la limite courante ; changer la limite relit. Rien n'est lu à l'ouverture de l'onglet tant qu'aucun set n'est choisi.
- Le set et la limite sont dans l'adresse : le lien se partage, **Aperçu** dans la liste des sets y mène directement et un rechargement relit le même set.
- Résumé : lignes lues, colonnes, durée, nombre de lignes correspondant à la recherche. Chemin résolu de la première ligne et avertissements de la requête (clé en double, colonne manquante) au-dessus du tableau.
- Recherche (toutes colonnes, insensible à la casse) et tri croissant / décroissant / d'origine par clic sur l'en-tête (`aria-sort`) agissent sur les lignes déjà lues. Valeurs nulles en `∅`, texte long tronqué avec infobulle, JSON affiché compact.
- Une nouvelle lecture annule celle en cours ; l'ancienne reste visible, atténuée, pendant la relecture d'un même set. L'aperçu utilise le brouillon courant du projet (modifications non enregistrées comprises). Onglet réservé aux administrateurs.
- Le texte de la requête n'est jamais journalisé côté serveur avec des valeurs ; seul le message d'erreur de la base est affiché.

## 7. Écran 4 — Exécutions (`#/executions`)

```
Exécutions        Projet [ Tous ▾ ]  État [ Tous ▾ ]  Période [ 7 jours ▾ ]
┌──────────────┬─────────────┬──────────┬────────┬─────────┬──────────────────┐
│ Début        │ Projet      │ Déclench.│ Durée  │ État    │ Résumé           │
├──────────────┼─────────────┼──────────┼────────┼─────────┼──────────────────┤
│ 22 nov 02:00 │ centre-nord │ horaire  │ 4 min  │ ✔ Réussi│ +12 ~40 −0 ✖0    │
│ 22 nov 03:00 │ centre-sud  │ horaire  │ 7 min  │ ◐ Partiel│ +0 ~40 −2 ✖3    │
│ 21 nov 16:12 │ essai       │ manuel   │ 12 s   │ ✖ Échoué│ erreur fatale 401│
└──────────────┴─────────────┴──────────┴────────┴─────────┴──────────────────┘
                                                              ‹ 1 2 3 ›
```

Légende du résumé : `+` nouvelles, `~` modifiées, `−` retirées, `✖` en erreur. Un run en cours affiche une barre et se met à jour en direct.

## 8. Écran 5 — Détail d'une exécution (`#/executions/:runId`)

```
‹ Exécutions / centre-sud — 22 nov 03:00                 ◐ Partiel · 7 min
Déclenchement : horaire · Complet : non · Simulation : non · v1.0.0 · host-01
[ Annuler l'exécution ]   (si en cours)

 Sets
┌───┬────────────┬──────────┬───────┬─────┬─────────┬────────┬────────┬───────┐
│ # │ Set        │ État     │ Lues  │ Nouv│ Modifiées│ Inchang│ Retirées│ Erreurs│
├───┼────────────┼──────────┼───────┼─────┼─────────┼────────┼────────┼───────┤
│ 1 │ sites      │ ✔ Réussi │ 12    │ 0   │ 0       │ 12     │ 0      │ 0     │
│ 2 │ eleves     │ ◐ Partiel│ 3 200 │ 0   │ 38      │ 3 162  │ 2      │ 3     │
│ 3 │ presences  │ ⏭ Ignoré │ —     │ —   │ —       │ —      │ —      │ —     │
└───┴────────────┴──────────┴───────┴─────┴─────────┴────────┴────────┴───────┘
 Un set « Ignoré » l'est parce qu'un set précédent a arrêté la progression.
 [ Journal de l'exécution ]
```

- Cliquer sur un set ouvre l'écran 6. Compteurs cliquables → écran 6 avec le filtre correspondant.
- Au-dessus : bandeau d'erreur fatale éventuel (message + piste de résolution).

## 9. Écran 6 — Changements d'un set (`#/executions/:runId/sets/:setRunId`)

```
‹ Exécution / eleves                     Filtre [ Toutes ▾ ]  Clé [ recherche ]
 Nouvelles 0 · Modifiées 38 · Retirées 2 · Erreurs 3
┌────────────┬──────────┬──────────────────────────┬──────────────────────────┐
│ Clé        │ Type     │ Colonnes modifiées       │ Résultat                 │
├────────────┼──────────┼──────────────────────────┼──────────────────────────┤
│ 1042 …     │ ~ Modif. │ email, permanentCode     │ ✔ 200                    │
│ 2210 …     │ ~ Modif. │ lastName                 │ ✖ 422 frequentation.…    │
│ 3377 …     │ − Retirée│ —                        │ ✔ 204 (suppression)      │
└────────────┴──────────┴──────────────────────────┴──────────────────────────┘
```

- Une ligne en erreur se déplie : code, message (`detail`), statut HTTP, nombre de tentatives.
- Si `storeValues` est actif : onglet « Avant / Après » par ligne ; sinon une note explique que les valeurs ne sont pas conservées.
- Export CSV de la liste filtrée (clés et colonnes, sans valeurs).

## 10. Écran 7 — Journal d'une exécution

Panneau/page : liste chronologique `heure · niveau · set · message`, filtres par niveau et par set, défilement automatique pendant l'exécution (désactivable), copie du texte.

## 11. Écran 8 — Paramètres (`#/parametres`)

```
Paramètres
 Magasin d'état      SQLite (data/parcours-sync.db)          [ Tester ]
 Authentification    Désactivée ⚠  — voir « Comment la sécuriser ? »
 Rétention           Conserver les exécutions [ 90 ] jours
 Version             1.0.0 · .NET 10 · linux-x64
 Fuseau du serveur   America/Toronto
```

Lecture seule pour la plupart des champs (ils viennent de la configuration) ; la rétention est modifiable.

## 12. Écran 9 — Aide / À propos

Rend les documents `docs/entra.md`, `docs/format-des-sets.md` et `docs/securite.md` (servis tels quels, convertis en HTML côté serveur à la volée), les licences tierces, et le lien du dépôt.

## 13. États transversaux

| État | Présentation |
|---|---|
| Chargement | squelette de tableau, `aria-busy` |
| Vide | message + action principale |
| Erreur réseau | bandeau « Impossible de joindre le service » + bouton Réessayer |
| 401 | redirection vers la connexion Entra (si activée) |
| 403 | message « Droits insuffisants », actions d'écriture masquées |
| Confirmation destructive | dialogue modal avec le nom de l'élément à retaper (suppression de projet) |

## 14. Composants réutilisables

`Layout`, `NavBar`, `Banner`, `Table` (tri, pagination, lignes dépliables), `StatusBadge` (icône + texte), `Counter`, `Tabs`, `Dialog`, `Toast`, `Field` (libellé, aide, erreur), `SecretField` (masqué + « Remplacer »), `CronField` (validation + aperçu), `CodeEditor` (zone monospace avec numéros de ligne), `EmptyState`, `Spinner`, `ProgressBar`.
