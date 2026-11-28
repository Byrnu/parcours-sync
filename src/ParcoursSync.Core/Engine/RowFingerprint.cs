namespace ParcoursSync.Core.Engine;

/// <summary>Empreintes hexadécimales de la ligne, de sa forme et de ses colonnes.</summary>
/// <param name="RowHash">Empreinte de la ligne entière.</param>
/// <param name="ShapeHash">Empreinte de la structure des colonnes.</param>
/// <param name="ColumnHashes">Empreintes individuelles indexées par nom de colonne.</param>
public sealed record RowFingerprint(string RowHash, string ShapeHash, IReadOnlyDictionary<string, string> ColumnHashes);
