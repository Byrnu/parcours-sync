# Sécuriser l'interface web avec Microsoft Entra ID (optionnel)

> **En bref :** par défaut l'interface n'écoute que sur la machine locale et n'a pas d'authentification. Pour l'exposer sur un réseau, activez Entra ID : connexion OIDC, deux rôles d'application (`ParcoursSync.Admin`, `ParcoursSync.Reader`). Comptez 10 minutes.

## 1. Inscrire l'application (portail Entra)

1. **Entra ID › Inscriptions d'applications › Nouvelle inscription.**
2. Nom : `parcours-sync`. Comptes : **ce répertoire seulement** (un seul locataire).
3. URI de redirection (type **Web**) : `https://<hôte>/signin-oidc`.
4. Après création, notez l'**ID d'application (client)** et l'**ID de répertoire (locataire)**.
5. **Authentification** : URL de déconnexion `https://<hôte>/signout-callback-oidc` ; **jetons d'ID** coché.
6. **Certificats et secrets** : créez un secret client (ou, mieux, un certificat) et notez sa valeur.

## 2. Créer les rôles d'application

**Rôles d'application › Créer un rôle d'application**, deux fois :

| Nom d'affichage | Valeur | Membres autorisés |
|---|---|---|
| Administrateur | `ParcoursSync.Admin` | Utilisateurs/groupes |
| Lecteur | `ParcoursSync.Reader` | Utilisateurs/groupes |

## 3. Attribuer les rôles

**Entra ID › Applications d'entreprise › parcours-sync › Utilisateurs et groupes › Ajouter** : affectez des utilisateurs ou des groupes à un rôle. Activez **Affectation requise** (Propriétés) pour que seuls les utilisateurs affectés puissent se connecter.

## 4. Configurer le service

Dans `appsettings.Production.json` ou par variables d'environnement (`Authentication__Entra__…`) :

```json
{
  "Authentication": {
    "Entra": {
      "Enabled": true,
      "TenantId": "<ID du répertoire>",
      "ClientId": "<ID de l'application>",
      "ClientSecret": "${ENTRA_CLIENT_SECRET}"
    }
  },
  "Server": {
    "Urls": "https://0.0.0.0:5280"
  }
}
```

- Le secret client doit venir d'une **variable d'environnement** ou du stockage de secrets du système, pas d'un fichier versionné.
- Publiez le service derrière HTTPS (certificat Kestrel ou proxy inverse). Les cookies d'authentification sont `Secure` et `SameSite=Lax`.

## 5. Vérifier

1. Ouvrez `https://<hôte>` : redirection vers la connexion Microsoft.
2. Après connexion, le nom apparaît en haut à droite ; le bandeau d'avertissement disparaît.
3. Un utilisateur sans rôle voit « Droits insuffisants » ; un `Reader` ne voit pas les boutons d'écriture.

## Dépannage

| Symptôme | Cause probable |
|---|---|
| `AADSTS50011` (URI de redirection) | l'URI de l'inscription ne correspond pas exactement à `https://<hôte>/signin-oidc` |
| Connexion réussie mais « Droits insuffisants » | rôle non attribué (étape 3) ou jeton émis avant l'attribution : se reconnecter |
| Boucle de redirection | proxy inverse qui ne transmet pas `X-Forwarded-Proto` : activer les en-têtes transférés |
| `invalid_client` | secret expiré ou mal copié |

## Sans Entra

Sans Entra, le service **refuse** d'écouter sur une adresse non locale, sauf réglage explicite `Server:AllowAnonymousRemote = true` (déconseillé ; un bandeau permanent l'affiche). Pour un usage réseau sans Entra, placez le service derrière un proxy inverse qui authentifie.
