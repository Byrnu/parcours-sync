// Libellés de l'interface en français.
/**
 * Libellés français indexés par les clés stables des composants.
 */
const labels = {
  app: "Parcours Sync", skip: "Aller au contenu", nav: "Navigation principale", projects: "Projets", runs: "Exécutions",
  settings: "Paramètres", help: "Aide", about: "À propos", signOut: "Déconnexion", anonymous: "Authentification désactivée",
  localOnly: "L’interface n’est accessible que depuis cette machine.", remote: "L’accès distant sans authentification est activé.",
  secure: "Comment sécuriser le service ?", loading: "Chargement…", unavailable: "Impossible de joindre le service.",
  retry: "Réessayer", forbidden: "Droits insuffisants.", save: "Enregistrer", cancel: "Annuler", close: "Fermer",
  done: "Opération terminée.", name: "Nom", schedule: "Horaire", timeZone: "Fuseau", lastRun: "Dernière exécution",
  nextRun: "Prochaine exécution", enabled: "Activé", disabled: "Désactivé", state: "État", actions: "Actions",
  newProject: "Nouveau projet", import: "Importer", export: "Exporter", duplicate: "Dupliquer", delete: "Supprimer",
  edit: "Modifier", runNow: "Exécuter", never: "Jamais exécuté", manual: "Manuel", synchronization: "Synchronisation",
  emptyProjects: "Aucun projet. Créez-en un ou importez un fichier.", noContent: "Aucun résultat.",
  confirmDelete: "Confirmer la suppression", typeName: "Retapez le nom exact du projet pour supprimer son état et son historique.",
  full: "Resynchronisation complète", dryRun: "Simulation", start: "Démarrer", follow: "Suivre",
  general: "Général", source: "Source", target: "Parcours", sets: "Sets", connection: "Chaîne de connexion",
  key: "Clé d’API", baseUrl: "URL de base", timeout: "Délai de lecture en secondes", requests: "Requêtes par minute",
  test: "Tester la connexion", connected: "Connexion réussie", nextTimes: "Prochains déclenchements",
  addSet: "Ajouter un set", up: "Monter", down: "Descendre", leave: "Quitter sans enregistrer les modifications ?",
  sql: "Requête source", rowKeyHint: "La première colonne identifie la ligne de façon unique.", preview: "Aperçu (10 lignes)",
  previewHint: "Les valeurs de l’aperçu ne sont pas enregistrées.", method: "Méthode", path: "Chemin",
  exclude: "Colonnes exclues du corps, séparées par des virgules", nulls: "Valeurs nulles", omit: "Omettre",
  jsonColumns: "Colonnes à interpréter comme JSON, séparées par des virgules",
  sendNull: "Envoyer null", idInBody: "Inclure la clé dans le corps", mode: "Mode", row: "Ligne", batch: "Lot",
  batchSize: "Taille du lot", batchProperty: "Propriété du tableau", onError: "En cas d’erreur",
  stop: "Arrêter le projet et ignorer les sets suivants", continue: "Continuer le set puis les suivants",
  onMissing: "Ligne disparue", ignore: "Ignorer", deleteRequest: "Chemin de suppression",
  storeValues: "Conserver les valeurs avant/après", personal: "Ces valeurs peuvent contenir des renseignements personnels.",
  all: "Toutes", project: "Projet", filter: "Filtrer", period: "Période", days7: "7 jours", days30: "30 jours",
  days90: "90 jours", started: "Début", duration: "Durée", trigger: "Déclenchement", summary: "Résumé",
  readers: "Lues", new: "Nouvelles", changed: "Modifiées", unchanged: "Inchangées", removed: "Retirées",
  failed: "En erreur", running: "En cours", succeeded: "Réussi", partial: "Partiel", skipped: "Ignoré",
  cancelled: "Annulé", pending: "En attente", cli: "CLI", scheduled: "Horaire",
  runDetail: "Détail de l’exécution", cancelRun: "Annuler l’exécution", logs: "Journal de l’exécution",
  setChanges: "Changements du set", type: "Type", rowKey: "Clé de ligne", columns: "Colonnes modifiées",
  outcome: "Résultat", attempts: "Tentatives", before: "Avant", after: "Après", noValues: "Valeurs non conservées.",
  downloadCsv: "Exporter CSV", previous: "Précédent", next: "Suivant", time: "Heure", level: "Niveau",
  message: "Message", followLog: "Défilement automatique", copy: "Copier", storage: "Magasin d’état",
  auth: "Authentification", retention: "Rétention en jours", version: "Version", serverZone: "Fuseau du serveur",
  entra: "Connexion Entra ID", setFormat: "Format des sets", security: "Sécurité", libraries: "Licences des bibliothèques",
  theme: "Thème de l’interface", light: "Clair", dark: "Sombre", system: "Système",
  breadcrumbs: "Fil d’Ariane", pagination: "Pagination", overview: "Aperçu", executionSummary: "Bilan de l’exécution",
  replace: "Remplacer", secretConfigured: "Secret configuré", projectActions: "Plus d’actions", projectSettings: "Configuration du projet", automationEnabled: "Exécution planifiée activée",
  cronHint: "Exemple : 0 2 * * * pour chaque jour à 2 h.", cronEmpty: "Sans horaire CRON, utilisez Exécuter dans la liste des projets.",
  noScheduledTimes: "Aucun déclenchement à venir.", draftChanged: "Modifications non enregistrées",
  applySet: "Appliquer au projet", applySetHint: "Enregistrez le projet pour conserver les modifications du set.",
  discardSet: "Quitter ce set sans appliquer les modifications ?", setRequest: "Appel API", setBehavior: "Comportement",
  noSets: "Ajoutez un set pour associer une requête source à un appel Parcours.",
  noRuns: "Aucune exécution pour ces filtres.", noChanges: "Aucun changement pour ces filtres.",
  noLogs: "Aucun événement pour ces filtres.", clearFilters: "Effacer les filtres", rowOrder: "Ordre",
  instance: "Instance du service", history: "Historique", retentionHint: "Les exécutions plus anciennes sont supprimées automatiquement.",
  helpTopic: "Documentation", connectionFailed: "Connexion en échec.", inactiveSet: "Set désactivé",
  runDescription: "Choisissez le mode d’exécution pour ce projet.",
  warning: "Avertissement", info: "Information", error: "Erreur", debug: "Diagnostic", missing: "Page introuvable.",
};
/**
 * Résout la clé utilisée par un composant et la retourne telle quelle si le libellé manque.
 * @param {string} key Clé du catalogue.
 * @returns {string} Libellé destiné au rendu.
 */
export const t = (key) => labels[key] ?? key;
