namespace ParcoursSync.Core.Sources;

/// <summary>Connexion source indisponible pour l'ensemble du projet.</summary>
public sealed class SourceUnavailableException()
    : InvalidOperationException("Impossible de se connecter à la base source.");
