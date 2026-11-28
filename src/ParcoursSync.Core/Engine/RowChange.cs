using ParcoursSync.Core.Domain;

namespace ParcoursSync.Core.Engine;

/// <summary>Résultat de la comparaison, avec les colonnes modifiées si connues.</summary>
/// <param name="Type">Classification issue de la comparaison d’empreintes.</param>
/// <param name="Columns">Noms des colonnes dont l’empreinte diffère, si le schéma est comparable.</param>
public sealed record RowChange(ChangeType Type, IReadOnlyList<string> Columns);
