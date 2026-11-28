using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace ParcoursSync.Core.Engine;

/// <summary>Réserve un tampon chiffré et réutilisable avant tout envoi d’un set.</summary>
internal sealed class PreparedSet : IAsyncDisposable
{
    /// <summary>Longueur en octets du nonce AES-GCM utilisé par chaque trame.</summary>
    private const int NonceLength = 12;
    /// <summary>Longueur en octets de l’étiquette d’authentification inscrite avec chaque trame.</summary>
    private const int TagLength = 16;
    /// <summary>Clés ordinales déjà rencontrées, utilisées pour détecter les doublons et les disparitions.</summary>
    private readonly HashSet<string> _keys = new(StringComparer.Ordinal);
    /// <summary>Chiffrement propre au tampon dont la clé vit uniquement en mémoire.</summary>
    private readonly AesGcm _cipher;
    /// <summary>Flux exclusif de trames chiffrées supprimé à la fermeture.</summary>
    private readonly FileStream _file;

    /// <summary>Ouvre un tampon temporaire exclusif dans le dossier de travail.</summary>
    public PreparedSet(string workPath)
    {
        Directory.CreateDirectory(workPath);
        var path = Path.Combine(workPath, $"set-{Guid.NewGuid():N}.tmp");
        _file = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 65536,
            FileOptions.Asynchronous | FileOptions.DeleteOnClose);
        var key = RandomNumberGenerator.GetBytes(32);
        _cipher = new AesGcm(key, TagLength);
        CryptographicOperations.ZeroMemory(key);
    }

    /// <summary>Nombre de clés distinctes ajoutées au tampon.</summary>
    public int Count => _keys.Count;

    /// <summary>Indique si la clé est présente dans le résultat préparé.</summary>
    public bool Contains(string key) => _keys.Contains(key);

    /// <summary>Rejette une clé répétée et ajoute une trame authentifiée au tampon.</summary>
    /// <param name="row">Ligne à ajouter après validation de sa structure.</param>
    /// <param name="cancellationToken">Signal d’annulation de l’écriture.</param>
    /// <exception cref="SetPreparationException">La clé est déjà dans le tampon.</exception>
    public async Task AppendAsync(PreparedRow row, CancellationToken cancellationToken)
    {
        if (!_keys.Add(row.Key))
        {
            throw new SetPreparationException("duplicate_key");
        }

        var plain = JsonSerializer.SerializeToUtf8Bytes(row);
        try
        {
            var frame = new byte[sizeof(int) + NonceLength + TagLength + plain.Length];
            BinaryPrimitives.WriteInt32BigEndian(frame, plain.Length);
            RandomNumberGenerator.Fill(frame.AsSpan(sizeof(int), NonceLength));
            _cipher.Encrypt(frame.AsSpan(sizeof(int), NonceLength), plain,
                frame.AsSpan(sizeof(int) + NonceLength + TagLength), frame.AsSpan(sizeof(int) + NonceLength, TagLength));
            await _file.WriteAsync(frame, cancellationToken);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }
    }

    /// <summary>Relit les lignes préparées dans l’ordre de lecture initial.</summary>
    public async IAsyncEnumerable<PreparedRow> ReadAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        _file.Position = 0;
        var header = new byte[sizeof(int)];
        while (_file.Position < _file.Length)
        {
            await _file.ReadExactlyAsync(header, cancellationToken);
            var length = BinaryPrimitives.ReadInt32BigEndian(header);
            var encrypted = new byte[NonceLength + TagLength + length];
            await _file.ReadExactlyAsync(encrypted, cancellationToken);
            yield return Decode(encrypted, length);
        }
    }

    /// <summary>Authentifie et déchiffre une trame, puis efface le tampon en clair.</summary>
    private PreparedRow Decode(byte[] encrypted, int length)
    {
        var clear = new byte[length];
        try
        {
            _cipher.Decrypt(encrypted.AsSpan(0, NonceLength),
                encrypted.AsSpan(NonceLength + TagLength), encrypted.AsSpan(NonceLength, TagLength), clear);
            return JsonSerializer.Deserialize<PreparedRow>(clear) ?? throw new InvalidDataException("La ligne préparée est illisible.");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(clear);
        }
    }

    /// <summary>Libère le chiffrement et ferme le fichier temporaire.</summary>
    public async ValueTask DisposeAsync()
    {
        _cipher.Dispose();
        await _file.DisposeAsync();
    }
}
