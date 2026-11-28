namespace ParcoursSync.Core.Sources;

/// <summary>Lecture invalide ou interrompue pendant le traitement d'un set.</summary>
public sealed class SourceQueryException(string code = "source_query_failed")
    : InvalidOperationException("Impossible de lire les lignes du set.")
{
    /// <summary>Code stable décrivant un refus ou une interruption de lecture.</summary>
    public string Code { get; } = code;
}
