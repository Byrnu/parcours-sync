namespace ParcoursSync.Core.Parcours;

/// <summary>Transporte la limite de débit et le nombre de tentatives entre le client et le handler.</summary>
internal sealed class ParcoursRequestContext(int requestsPerMinute)
{
    /// <summary>Débit demandé pour cette requête sur son origine.</summary>
    public int RequestsPerMinute { get; } = requestsPerMinute;
    /// <summary>Nombre d’envois réellement effectués par le handler.</summary>
    public int Attempts { get; set; }
}
