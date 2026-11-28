using ParcoursSync.Core.Domain;
using ParcoursSync.Core.Engine;

namespace ParcoursSync.Core.Storage;

/// <summary>Modification de l'état ou de l'historique à appliquer après traitement d'une ligne.</summary>
/// <param name="Key">Clé de ligne issue de la première colonne.</param>
/// <param name="Seen">Indique si le run courant a observé la clé dans la source.</param>
/// <param name="Synced">Nouvelle empreinte à enregistrer si la cible a confirmé la synchronisation.</param>
/// <param name="DeletePath">Chemin de suppression résolu, lorsqu’il a été conservé.</param>
/// <param name="DeleteState">Demande de retirer l’état courant de la clé du magasin.</param>
/// <param name="Change">Modification à consigner dans l’historique, si présente.</param>
/// <param name="RecordMissing">Marque une disparition déjà consignée jusqu’au retour de la clé.</param>
public sealed record RowMutation(
    string Key,
    bool Seen = false,
    RowFingerprint? Synced = null,
    string? DeletePath = null,
    bool DeleteState = false,
    RowChangeInfo? Change = null,
    bool RecordMissing = false)
{
    /// <summary>Retourne le nom du type afin de protéger la clé et les valeurs d’historique.</summary>
    public override string ToString() => nameof(RowMutation);
}
