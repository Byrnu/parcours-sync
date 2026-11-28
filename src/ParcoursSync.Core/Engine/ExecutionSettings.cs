namespace ParcoursSync.Core.Engine;

/// <summary>Dossier de travail éphémère de l'exécution.</summary>
/// <param name="WorkPath">Répertoire de travail utilisé par les tampons temporaires d’exécution.</param>
public sealed record ExecutionSettings(string WorkPath);
