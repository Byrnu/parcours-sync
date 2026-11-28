using System.Globalization;
using ParcoursSync.Core.Domain;
using ParcoursSync.Core.Engine;

namespace ParcoursSync.Tests;

/// <summary>Vérifie la stabilité des empreintes et le classement des lignes entre deux lectures.</summary>
public sealed class ChangeDetectorTests
{
    /// <summary>Vérifie que deux représentations Unicode équivalentes produisent la même empreinte.</summary>
    [Fact]
    public void Compute_EquivalentUnicode_ProducesSameHash()
    {
        Assert.Equal(Hash("caf\u00e9").RowHash, Hash("cafe\u0301").RowHash);
    }

    /// <summary>Vérifie que la valeur nulle, le type et les espaces contribuent distinctement à l’empreinte.</summary>
    [Fact]
    public void Compute_NullTypeAndWhitespace_AreDistinct()
    {
        var hashes = new[] { Hash(null), Hash("null"), Hash("1"), Hash(1), Hash("1 ") };

        Assert.Equal(5, hashes.Select(hash => hash.RowHash).Distinct(StringComparer.Ordinal).Count());
    }

    /// <summary>Vérifie le même résultat d’empreinte sous plusieurs cultures.</summary>
    [Theory]
    [InlineData("fr-CA")]
    [InlineData("en-US")]
    public void Compute_TypedSnapshot_IsCultureInvariant(string culture)
    {
        var row = new RowSnapshot([new("id", 1), new("prix", 1.25m), new("jour", new DateOnly(2026, 11, 17))]);
        var expected = RowHasher.Compute(row);
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);

            var actual = RowHasher.Compute(row);

            Assert.Equal(expected.RowHash, actual.RowHash);
            Assert.Equal("1", row.Key.Value);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>Vérifie que le détail du changement se limite à la colonne effectivement modifiée.</summary>
    [Fact]
    public void Classify_ChangedValue_ReportsOnlyChangedColumn()
    {
        var change = ChangeDetector.Classify(Hash("après"), Hash("avant"));

        Assert.Equal(ChangeType.Changed, change.Type);
        Assert.Equal("nom", Assert.Single(change.Columns));
    }

    /// <summary>Vérifie que le résultat ne fournit pas de détail de colonnes lorsque les schémas diffèrent.</summary>
    [Fact]
    public void Classify_ChangedShape_ReportsNoColumnDetail()
    {
        var current = RowHasher.Compute(new RowSnapshot([new("id", "A"), new("alias", "nom")]));

        var change = ChangeDetector.Classify(current, Hash("nom"));

        Assert.Equal(ChangeType.Changed, change.Type);
        Assert.Empty(change.Columns);
    }

    /// <summary>Vérifie les quatre décisions de reprise selon la présence de la ligne et le mode complet.</summary>
    [Fact]
    public void Classify_NewUnchangedFullAndRemoved_ReturnsExpectedStates()
    {
        var fingerprint = Hash("nom");

        Assert.Equal(ChangeType.New, ChangeDetector.Classify(fingerprint, null).Type);
        Assert.Equal(ChangeType.Unchanged, ChangeDetector.Classify(fingerprint, fingerprint).Type);
        Assert.Equal(ChangeType.Changed, ChangeDetector.Classify(fingerprint, null, full: true).Type);
        Assert.Equal(ChangeType.Removed, ChangeDetector.Classify(null, fingerprint).Type);
    }

    /// <summary>Vérifie qu’une valeur nulle ou vide ne peut identifier une ligne.</summary>
    [Fact]
    public void Key_NullAndBlankValues_AreRejected()
    {
        Assert.Throws<ArgumentException>(() => new RowSnapshot([new("id", null)]));
        Assert.Throws<ArgumentException>(() => new RowSnapshot([new("id", " ")]));
    }

    /// <summary>Construit l’empreinte d’un instantané minimal de test.</summary>
    private static RowFingerprint Hash(object? value) => RowHasher.Compute(new RowSnapshot([new("id", "A"), new("nom", value)]));
}
