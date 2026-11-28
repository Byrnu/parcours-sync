using System.Buffers.Binary;
using System.Collections.ObjectModel;
using System.Security.Cryptography;
using System.Text;
using ParcoursSync.Core.Domain;

namespace ParcoursSync.Core.Engine;

/// <summary>Produit les empreintes d'une ligne dans l'ordre des colonnes de la source.</summary>
public static class RowHasher
{
    /// <summary>Calcule les empreintes de la structure, de chaque colonne et de la ligne entière.</summary>
    public static RowFingerprint Compute(RowSnapshot row)
    {
        ArgumentNullException.ThrowIfNull(row);
        using var shape = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using var line = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var columns = new Dictionary<string, string>(row.Columns.Count, StringComparer.Ordinal);
        Span<byte> count = stackalloc byte[sizeof(int)];
        BinaryPrimitives.WriteInt32BigEndian(count, row.Columns.Count);
        line.AppendData(count);
        foreach (var column in row.Columns)
        {
            var nameBytes = Encoding.UTF8.GetBytes(column.Name);
            BinaryPrimitives.WriteInt32BigEndian(count, nameBytes.Length);
            shape.AppendData(count);
            shape.AppendData(nameBytes);

            var value = column.Value is DBNull ? null : column.Value;
            var type = value?.GetType().FullName ?? "null";
            var canonicalValue = value is null ? string.Empty : ScalarValue.CanonicalText(value);
            var bytes = SHA256.HashData(Encoding.UTF8.GetBytes($"{column.Name}\0{type}\0{canonicalValue}"));
            line.AppendData(bytes);
            columns.Add(column.Name, Convert.ToHexString(bytes));
        }

        return new RowFingerprint(
            Convert.ToHexString(line.GetHashAndReset()),
            Convert.ToHexString(shape.GetHashAndReset()),
            new ReadOnlyDictionary<string, string>(columns));
    }
}
