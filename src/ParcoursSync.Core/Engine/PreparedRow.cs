using ParcoursSync.Core.Parcours;

namespace ParcoursSync.Core.Engine;

/// <summary>Représentation sérialisable d’une ligne validée, avec son empreinte et les chemins résolus.</summary>
/// <param name="Key">Clé de ligne issue de la première colonne.</param>
/// <param name="Fingerprint">Empreintes de la ligne et de son schéma.</param>
/// <param name="Request">Opération vers Parcours prête à être envoyée, si le rendu a réussi.</param>
/// <param name="DeletePath">Chemin de suppression résolu, lorsqu’il a été conservé.</param>
/// <param name="ErrorCode">Code technique de l’échec, si connu.</param>
internal sealed record PreparedRow(
    string Key,
    RowFingerprint Fingerprint,
    ParcoursRequest? Request,
    string? DeletePath,
    string? ErrorCode)
{
    /// <summary>Retourne le nom du type pour garder la clé et le corps hors des diagnostics.</summary>
    public override string ToString() => nameof(PreparedRow);
}
