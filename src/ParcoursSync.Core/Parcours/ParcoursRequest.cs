using System.Text.Json;

namespace ParcoursSync.Core.Parcours;

/// <summary>Appel d'écriture construit pour une cible Parcours.</summary>
/// <param name="Method">Verbe HTTP de l’opération.</param>
/// <param name="Path">Chemin relatif rendu pour l’API v1.</param>
/// <param name="Body">Corps JSON à envoyer, si l’opération l’exige.</param>
public sealed record ParcoursRequest(string Method, string Path, JsonElement? Body = null)
{
    /// <summary>Retourne le nom du type pour éviter d’exposer le chemin résolu et le corps.</summary>
    public override string ToString() => nameof(ParcoursRequest);
}
