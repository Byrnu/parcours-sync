using System.Data.SqlTypes;
using ParcoursSync.Core.Configuration;
using ParcoursSync.Core.Domain;
using ParcoursSync.Core.Engine;
using ParcoursSync.Core.Parcours;
using ParcoursSync.Core.Security;
using ParcoursSync.Core.Storage;

namespace ParcoursSync.Tests;

/// <summary>Vérifie les contrats des modèles, le format des valeurs et les protections contre l’exposition de données.</summary>
public sealed class BackendModelsTests
{
    /// <summary>Vérifie que plusieurs défauts de définition sont renvoyés avec leur chemin individuel.</summary>
    [Fact]
    public void Validate_InvalidDefinition_ReturnsFieldErrors()
    {
        var duplicate = Guid.NewGuid();
        var invalidBatch = new SyncSet
        {
            Id = duplicate,
            Mode = SyncMode.Batch,
            Batch = new BatchSettings { Size = 0, ItemsProperty = "" },
            Request = new RequestTemplate { Method = "INVALIDE", Path = "/api/v1/presences/{id}" },
            DeleteRequest = new DeleteRequestTemplate { Method = "PUT", Path = "" },
            OnMissing = MissingBehavior.Delete,
        };
        var project = new Project
        {
            Version = 2,
            Source = new SourceSettings { CommandTimeoutSeconds = 0 },
            Target = new TargetSettings { BaseUrl = "http://example.test", RequestsPerMinute = -1 },
            Schedule = new ScheduleSettings { Cron = "0 2", TimeZone = "No/Such/Zone" },
            Sets = [invalidBatch, invalidBatch, null!],
        };

        var errors = ProjectValidator.Validate(project);

        Assert.Contains(errors, issue => issue.Code == "unsupported_version");
        Assert.Contains(errors, issue => issue.Code == "invalid_timeout");
        Assert.Contains(errors, issue => issue.Code == "invalid_base_url");
        Assert.Contains(errors, issue => issue.Code == "invalid_cron");
        Assert.Contains(errors, issue => issue.Code == "invalid_time_zone");
        Assert.Contains(errors, issue => issue.Code == "duplicate_id");
        Assert.Contains(errors, issue => issue.Code == "batch_path");
        Assert.Contains(errors, issue => issue.Code == "invalid_batch_size");
        Assert.Contains(errors, issue => issue.Path.EndsWith("deleteRequest.method", StringComparison.Ordinal));
    }

    /// <summary>Vérifie que les noms invalides et en double apparaissent dans le même diagnostic.</summary>
    [Fact]
    public void ValidateColumns_DuplicateAndInvalidNames_AreReportedTogether()
    {
        var set = new SyncSet
        {
            DeleteRequest = new DeleteRequestTemplate { Path = "/api/v1/sites/{code}" },
            Request = new RequestTemplate { JsonColumns = ["absente"] },
        };

        var errors = ProjectValidator.ValidateColumns(set, ["id", "", "id"]);

        Assert.Contains(errors, error => error.Code == "invalid_columns");
        Assert.Contains(errors, error => error.Code == "duplicate_column");
        Assert.Contains(errors, error => error.Code == "path_unknown_column");
        Assert.Contains(errors, error => error.Code == "body_unknown_column");
    }

    /// <summary>Vérifie les représentations invariantes des valeurs scalaires lues.</summary>
    [Fact]
    public void CanonicalText_UsesDeterministicRepresentations()
    {
        Assert.Equal("é", ScalarValue.CanonicalText('é'));
        Assert.Equal("false", ScalarValue.CanonicalText(false));
        Assert.Equal("AQI=", ScalarValue.CanonicalText(new byte[] { 1, 2 }));
        Assert.Equal("12:00:00.0000000", ScalarValue.CanonicalText(new TimeOnly(12, 0)));
        Assert.Equal("00:03:00", ScalarValue.CanonicalText(TimeSpan.FromMinutes(3)));
        Assert.Equal("2026-11-17T12:00:00.0000000Z", ScalarValue.CanonicalText(new DateTime(2026, 11, 17, 12, 0, 0, DateTimeKind.Utc)));
        Assert.Equal("2026-11-17T12:00:00.0000000+00:00",
            ScalarValue.CanonicalText(new DateTimeOffset(2026, 11, 17, 12, 0, 0, TimeSpan.Zero)));
        Assert.Equal("00000000-0000-0000-0000-000000000000", ScalarValue.CanonicalText(Guid.Empty));
        Assert.Equal("1.5", ScalarValue.CanonicalText(1.5d));
        Assert.Equal("1.5", ScalarValue.CanonicalText(1.5f));
        Assert.Equal("1.5", ScalarValue.CanonicalText(new SqlDecimal(1.5m)));
        Assert.Throws<ArgumentException>(() => ScalarValue.CanonicalText(double.NaN));
    }

    /// <summary>Vérifie que le formatage de diagnostic garde les secrets et les valeurs hors de sa sortie.</summary>
    [Fact]
    public void Format_ObjectsWithSecretsOrRowData_DoNotExposeTheirValues()
    {
        Assert.Equal(nameof(Project), new Project { Name = "valeur" }.ToString());
        Assert.Equal(nameof(SourceSettings), new SourceSettings { ConnectionString = "valeur" }.ToString());
        Assert.Equal(nameof(TargetSettings), new TargetSettings { ApiKey = "valeur" }.ToString());
        Assert.Equal(nameof(SyncSet), new SyncSet { Sql = "valeur" }.ToString());
        Assert.Equal(nameof(RowColumn), new RowColumn("nom", "valeur").ToString());
        Assert.Equal(nameof(RowKey), new RowKey("valeur").ToString());
        Assert.Equal(nameof(RowChangeInfo), new RowChangeInfo("valeur", ChangeType.New, [], After: "valeur").ToString());
        Assert.Equal(nameof(ParcoursRequest), new ParcoursRequest("PUT", "/api/v1/valeur").ToString());
        var fp = RowHasher.Compute(new RowSnapshot([new("id", "A")]));
        Assert.Equal(nameof(PreparedRow), new PreparedRow("valeur", fp, null, null, null).ToString());
        Assert.Equal(nameof(RowMutation), new RowMutation("valeur").ToString());
    }

    /// <summary>Vérifie les valeurs nulles explicites et les nombres typés dans le corps JSON.</summary>
    [Fact]
    public void RenderBody_ExplicitNullAndTypedNumbers_WritesParcoursJson()
    {
        var row = new RowSnapshot([
            new("id", 1), new("time", new TimeOnly(12, 34, 56)), new("amount", new SqlDecimal(1.5m)),
            new("empty", null), new("excluded", "interne"),
        ]);
        var template = new RequestTemplate { BodyExclude = ["excluded"], NullHandling = NullHandling.Null, IdInBody = true };

        var body = RequestRenderer.RenderBody(template, row);

        Assert.Equal("12:34", body.GetProperty("time").GetString());
        Assert.Equal(1.5m, body.GetProperty("amount").GetDecimal());
        Assert.Equal(1, body.GetProperty("id").GetInt32());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, body.GetProperty("empty").ValueKind);
        Assert.False(body.TryGetProperty("excluded", out _));
        Assert.Equal("path_unknown_column", Assert.Throws<RequestRenderingException>(() =>
            RequestRenderer.RenderPath("/api/v1/sites/{absent}", row)).Code);
        Assert.Equal("path_invalid", Assert.Throws<RequestRenderingException>(() =>
            RequestRenderer.RenderPath("/autre/{id}", row)).Code);
    }

    /// <summary>Vérifie la résolution tardive d’une référence et le retrait des valeurs directes à l’export.</summary>
    [Fact]
    public void Resolve_EnvironmentReference_ExpandsWithoutExportingLiteralSecrets()
    {
        const string variable = "PARCOURS_SYNC_TEST_SAMPLE_REFERENCE";
        const string reference = "${PARCOURS_SYNC_TEST_SAMPLE_REFERENCE}";
        try
        {
            Environment.SetEnvironmentVariable(variable, "valeur-fictive");

            Assert.Equal("avant=valeur-fictive", SecretReference.Resolve("avant=" + reference));
            Assert.Equal(reference, SecretReference.Export(reference));
            Assert.Empty(SecretReference.Export("avant=" + reference));
        }
        finally
        {
            Environment.SetEnvironmentVariable(variable, null);
        }

        Assert.Throws<InvalidOperationException>(() => SecretReference.Resolve(reference));
    }

    /// <summary>Vérifie les résultats de simulation pour une connexion et un lot sans transport HTTP.</summary>
    [Fact]
    public async Task DryRun_SimulatesBatchAndConnectionWithoutAClient()
    {
        var client = new DryRunParcoursClient();
        var target = new TargetSettings();
        var request = new ParcoursRequest("PUT", "/api/v1/presences");

        Assert.True((await client.TestConnectionAsync(target, CancellationToken.None)).IsSuccess);
        Assert.All(await client.SendBatchAsync(target, request, 2, CancellationToken.None),
            outcome => Assert.Equal(ApiOutcomeKind.Unchanged, outcome.Kind));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Task.Run(() =>
            client.SendAsync(target, request, new CancellationToken(canceled: true))));
    }

    /// <summary>Vérifie qu’un résultat réussi ne peut pas être compté comme une ligne en erreur.</summary>
    [Fact]
    public void Record_SuccessfulFailureClassification_RejectsInconsistentState()
    {
        var now = new DateTimeOffset(2026, 11, 22, 0, 0, 0, TimeSpan.Zero);
        var run = new RunInfo(Guid.NewGuid(), Guid.NewGuid(), RunTrigger.Cli, RunStatus.Running, false, false, now,
            null, null, "test", "1.0");
        var set = new SetRunInfo(Guid.NewGuid(), run.Id, Guid.NewGuid(), "test", 0, SetRunStatus.Running,
            new SyncCounters(), now, null, null);
        var execution = new SetExecution(new SyncSet(), run, set);

        Assert.Throws<ArgumentOutOfRangeException>(() => execution.Record(ChangeType.Failed, new ApiOutcome(ApiOutcomeKind.Created)));
    }
}
