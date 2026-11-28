namespace ParcoursSync.Core.Configuration;

/// <summary>Erreur de définition avec un chemin vers le champ concerné.</summary>
/// <param name="Path">Chemin JSON du champ concerné.</param>
/// <param name="Code">Code stable utilisé pour identifier la règle en échec.</param>
/// <param name="Message">Explication destinée à l’utilisateur.</param>
public sealed record DefinitionError(string Path, string Code, string Message);
