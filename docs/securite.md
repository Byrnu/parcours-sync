# Sécurité

> **En bref :** l'outil manipule des données d'élèves et une clé d'API d'écriture. Principes : moindre privilège, aucune donnée de ligne conservée par défaut, secrets chiffrés, interface fermée par défaut.

## Actifs sensibles

| Actif | Risque | Mesure |
|---|---|---|
| Données des lignes (renseignements personnels) | fuite, conservation inutile | empreintes seulement dans le magasin ; `storeValues` désactivé par défaut ; aucune valeur dans les journaux ; aperçu éphémère (25 à 250 lignes ou toutes, plafonnées à 20 000 ; non conservé, réservé aux administrateurs) |
| Clé d'API Parcours | usurpation d'écriture | `${VARIABLE}` ou chiffrement Data Protection ; masquée dans l'interface ; portées minimales ; rotation avant expiration |
| Chaîne de connexion source | accès à la base | compte SQL **lecture seule**, limité aux objets nécessaires ; masquée ; chiffrée |
| Interface web | prise de contrôle | loopback par défaut ; Entra optionnel ; rôles Admin/Reader ; CSRF ; CSP stricte |
| Dossier `data/` | vol de l'état et des clés | droits restreints au compte du service ; sauvegardes protégées |

## Mesures techniques

- **Lecture seule côté source** : transaction ouverte puis annulée ; la documentation exige un compte sans droit d'écriture.
- **Chemins d'appel** : les valeurs insérées dans un chemin sont **encodées** ; un chemin ne peut pas sortir de la base `target.baseUrl` (hôte et schéma figés).
- **HTTPS requis** pour `target.baseUrl` (HTTP refusé sauf `localhost`).
- **Interface** : en-têtes `Content-Security-Policy` (scripts et styles locaux uniquement), `X-Content-Type-Options`, `Referrer-Policy: no-referrer`, `frame-ancestors 'none'`. Jetons antiforgery sur toute écriture. Aucun `dangerouslySetInnerHTML`.
- **Journaux** : aucune valeur de ligne, aucun secret ; les messages d'erreur de la base sont filtrés des valeurs littérales quand c'est possible.
- **Dépendances** : versions figées, Dependabot, audit `dotnet list package --vulnerable` en intégration continue.
- **Chaîne d'approvisionnement de l'interface** : bibliothèques JavaScript copiées avec somme de contrôle (SHA-256) consignée dans `wwwroot/lib/CHECKSUMS.txt`, vérifiée par les tests.

## Validation de sécurité automatisée

| Contrôle | Où | Quand | Ce qu'il détecte |
|---|---|---|---|
| **Audit NuGet** (`NuGetAudit`, niveau `low`, dépendances transitives) | `Directory.Build.props` | à chaque restauration/compilation | dépendance vulnérable : avertissement `NU1901`–`NU1904`, donc **erreur** (avertissements = erreurs) |
| **Sources NuGet verrouillées** | `nuget.config` | à chaque restauration | une seule source (nuget.org) + mappage de sources : pas de dépôt privé ni de confusion de dépendances |
| **Analyseurs de sécurité .NET** (catégorie `Security`) | `.editorconfig` | à la compilation | usages dangereux de l'API (ex. commande non constante : CA2100, cryptographie faible, désérialisation) ; toute exception est justifiée dans le code |
| **`scripts/security-check`** (`.ps1` / `.sh`) | local et CI | avant chaque fusion | dépendances vulnérables, **secrets en clair** (clés `csf_…`, clés privées, jetons, mots de passe de connexion), ressources externes et JavaScript dangereux dans l'interface, outillage Node, sommes de contrôle des bibliothèques copiées, réglages dangereux |

Lancer localement avant une fusion :

```powershell
./scripts/security-check.ps1    # Windows
```
```sh
./scripts/security-check.sh     # Linux
```

Les contrôles **échouent fermé** : si les sources NuGet sont injoignables, le contrôle des dépendances est en échec plutôt que silencieusement réussi. Le script n'affiche que `fichier:ligne` pour un secret suspecté, jamais sa valeur. Une alerte confirmée sur un secret implique de **le révoquer**, pas seulement de le retirer du code.

## Conformité (Québec — Loi 25)

- Minimisation : seules les colonnes nécessaires à Parcours doivent être sélectionnées par les sets.
- Aucune copie durable des renseignements personnels dans le magasin par défaut.
- L'option `storeValues` crée une copie : l'activer est une décision documentée de l'exploitant (finalité, durée — voir la rétention).
- Les accès à l'interface (si Entra est actif) sont traçables dans les journaux d'Entra.

## Signaler une vulnérabilité

Voir [SECURITY.md](../SECURITY.md).
