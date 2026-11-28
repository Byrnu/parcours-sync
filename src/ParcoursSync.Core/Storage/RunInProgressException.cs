namespace ParcoursSync.Core.Storage;

/// <summary>Une exécution est déjà active pour le projet.</summary>
public sealed class RunInProgressException() : InvalidOperationException("Une exécution est déjà en cours pour ce projet.");
