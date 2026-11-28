namespace ParcoursSync.Core.Storage;

/// <summary>Le nom de projet est déjà utilisé dans le magasin.</summary>
public sealed class ProjectNameTakenException() : InvalidOperationException("Le nom de projet est déjà utilisé.");
