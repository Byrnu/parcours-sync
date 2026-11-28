namespace ParcoursSync.Cli;

/// <summary>Signale que le projet demandé est absent du magasin.</summary>
internal sealed class ProjectNotFoundException() : InvalidOperationException("Projet introuvable.");
