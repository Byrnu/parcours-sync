namespace ParcoursSync.Core.Domain;

/// <summary>Modes et sélection des sets d'une exécution.</summary>
/// <param name="Full">Force le renvoi des lignes, y compris celles dont l’empreinte est inchangée.</param>
/// <param name="DryRun">Simule les opérations Parcours et produit un historique de simulation.</param>
/// <param name="SetIds">Identifiants des sets à traiter. Une valeur nulle sélectionne les sets selon la définition.</param>
public sealed record RunOptions(bool Full = false, bool DryRun = false, IReadOnlySet<Guid>? SetIds = null);
