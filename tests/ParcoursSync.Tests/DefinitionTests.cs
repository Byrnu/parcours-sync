using ParcoursSync.Core.Configuration;
using ParcoursSync.Core.Domain;

namespace ParcoursSync.Tests;

/// <summary>Vérifie le contrat du document de configuration et les règles de validation.</summary>
public sealed class DefinitionTests
{
    /// <summary>Vérifie les valeurs par défaut d’une définition minimale.</summary>
    [Fact]
    public void Deserialize_MinimalDefinition_AppliesDefaults()
    {
        const string json = """
            {"version":1,"name":"simulation","source":{"connectionString":"${SOURCE}"},
             "target":{"baseUrl":"https://example.test","apiKey":"${TOKEN}"},
             "sets":[{"name":"premier","sql":"définition","request":{"path":"/api/v1/sites/{id}"}}]}
            """;

        var project = ProjectJson.Deserialize(json);

        Assert.Empty(ProjectValidator.Validate(project));
        Assert.True(project.Enabled);
        var set = Assert.Single(project.Sets);
        Assert.True(set.StopOnError);
        Assert.Equal(SyncMode.Row, set.Mode);
        Assert.Equal("PUT", set.Request.Method);
        Assert.Equal(MissingBehavior.Ignore, set.OnMissing);
    }

    /// <summary>Vérifie l’identité, l’ordre et les options des sets après sérialisation et relecture.</summary>
    [Fact]
    public void RoundTrip_OrderedSets_PreservesIdentityAndOptions()
    {
        var first = new SyncSet { Id = Guid.NewGuid(), Name = "premier", Mode = SyncMode.Batch };
        var second = new SyncSet { Id = Guid.NewGuid(), Name = "deuxième", StopOnError = false };
        var project = new Project { Name = "simulation", Sets = [first, second] };

        var restored = ProjectJson.Deserialize(ProjectJson.Serialize(project));

        Assert.Equal([first.Id, second.Id], restored.Sets.Select(set => set.Id));
        Assert.Equal(SyncMode.Batch, restored.Sets[0].Mode);
        Assert.False(restored.Sets[1].StopOnError);
    }

    /// <summary>Vérifie le rejet des chemins externes, ambigus ou mal formés.</summary>
    [Theory]
    [InlineData("//example.test/api/v1/x")]
    [InlineData("/api/v1/../admin")]
    [InlineData("/api/v1/%2e%2e/admin")]
    [InlineData("/api/v1/sites/{id")]
    [InlineData("/api/v1/sites?id={id}")]
    public void ValidatePath_UnsafeOrMalformed_ReturnsError(string path)
    {
        Assert.NotEmpty(ProjectValidator.ValidatePath(path));
    }

    /// <summary>Vérifie le diagnostic d’une colonne requise par le chemin qui manque à la source.</summary>
    [Fact]
    public void ValidateColumns_MissingPlaceholder_ReturnsError()
    {
        var set = new SyncSet { Request = new RequestTemplate { Path = "/api/v1/sites/{code}" } };

        var error = Assert.Single(ProjectValidator.ValidateColumns(set, ["id", "name"]));

        Assert.Equal("path_unknown_column", error.Code);
    }

    /// <summary>Vérifie le rapport conjoint d’une suppression incompatible et d’une collision de noms.</summary>
    [Fact]
    public void Validate_BatchDeletionAndDuplicateNames_ReturnsBothErrors()
    {
        var set = new SyncSet
        {
            Name = "présences",
            Sql = "définition",
            Mode = SyncMode.Batch,
            OnMissing = MissingBehavior.Delete,
            Request = new RequestTemplate { Path = "/api/v1/presences" },
        };
        var project = new Project
        {
            Name = "simulation",
            Source = new SourceSettings { ConnectionString = "${SOURCE}" },
            Target = new TargetSettings { BaseUrl = "https://example.test", ApiKey = "${TOKEN}" },
            Sets = [set, set],
        };

        var errors = ProjectValidator.Validate(project);

        Assert.Contains(errors, error => error.Code == "batch_delete");
        Assert.Contains(errors, error => error.Code == "duplicate_name");
    }
}
