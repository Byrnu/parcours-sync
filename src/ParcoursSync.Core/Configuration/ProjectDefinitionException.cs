namespace ParcoursSync.Core.Configuration;

/// <summary>Définition refusée à une frontière de l'application.</summary>
public sealed class ProjectDefinitionException(IReadOnlyList<DefinitionError> errors)
    : InvalidOperationException("La définition du projet est invalide.")
{
    /// <summary>Liste des erreurs structurées. Le chemin situe le champ dans la définition.</summary>
    public IReadOnlyList<DefinitionError> Errors { get; } = errors;
}
