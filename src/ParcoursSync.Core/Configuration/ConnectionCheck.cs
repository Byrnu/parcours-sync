namespace ParcoursSync.Core.Configuration;

/// <summary>Résultat public du test d'une connexion.</summary>
/// <param name="Target">Composant vérifié, soit la source ou Parcours.</param>
/// <param name="Succeeded">Indique si le contrôle a réussi.</param>
/// <param name="Milliseconds">Durée du contrôle de connexion, en millisecondes.</param>
/// <param name="Message">Diagnostic publiable éventuellement associé à l’échec.</param>
public sealed record ConnectionCheck(string Target, bool Succeeded, double Milliseconds, string? Message = null);
