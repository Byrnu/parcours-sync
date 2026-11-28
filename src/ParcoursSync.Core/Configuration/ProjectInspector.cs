using ParcoursSync.Core.Domain;
using ParcoursSync.Core.Parcours;
using ParcoursSync.Core.Sources;

namespace ParcoursSync.Core.Configuration;

/// <summary>Vérifications de santé et de schéma partagées entre les hôtes.</summary>
public sealed class ProjectInspector(IRowSource source, IParcoursClient client, TimeProvider clock)
{
    /// <summary>Vérifie en parallèle l’accès à la source et à l’API Parcours.</summary>
    public async Task<IReadOnlyList<ConnectionCheck>> TestConnectionsAsync(Project project, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(project);
        var sourceCheck = TestSourceAsync(project.Source, cancellationToken);
        var targetCheck = TestTargetAsync(project.Target, cancellationToken);
        return await Task.WhenAll(sourceCheck, targetCheck);
    }

    /// <summary>Compare les colonnes des sets actifs à leurs gabarits et rapporte les défauts par champ.</summary>
    public async Task<IReadOnlyList<DefinitionError>> ValidateSourceAsync(Project project, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(project);
        var errors = new List<DefinitionError>();
        for (var index = 0; index < project.Sets.Count; index++)
        {
            var set = project.Sets[index];
            if (!set.Enabled)
            {
                continue;
            }

            var path = $"$.sets[{index}]";
            try
            {
                await using var reader = await source.OpenAsync(project.Source, set, cancellationToken);
                errors.AddRange(ProjectValidator.ValidateColumns(set, reader.Columns).Select(error => error with
                {
                    Path = path + error.Path[1..],
                }));
            }
            catch (SourceQueryException)
            {
                errors.Add(new($"{path}.sql", "source_query_failed", "Impossible de lire la définition du set."));
            }
            catch (SourceUnavailableException)
            {
                errors.Add(new("$.source.connectionString", "source_unavailable", "Impossible de se connecter à la base source."));
                break;
            }
        }

        return errors;
    }

    /// <summary>Mesure l’ouverture d’une connexion à la source et restitue un échec publiable.</summary>
    private async Task<ConnectionCheck> TestSourceAsync(SourceSettings settings, CancellationToken cancellationToken)
    {
        var started = clock.GetTimestamp();
        try
        {
            await source.TestConnectionAsync(settings, cancellationToken);
            return new ConnectionCheck("source", true, clock.GetElapsedTime(started).TotalMilliseconds);
        }
        catch (SourceUnavailableException exception)
        {
            return new ConnectionCheck("source", false, clock.GetElapsedTime(started).TotalMilliseconds, exception.Message);
        }
    }

    /// <summary>Mesure la vérification HTTP du contrat et de la clé Parcours.</summary>
    private async Task<ConnectionCheck> TestTargetAsync(TargetSettings settings, CancellationToken cancellationToken)
    {
        var started = clock.GetTimestamp();
        var result = await client.TestConnectionAsync(settings, cancellationToken);
        return new ConnectionCheck("parcours", result.IsSuccess, clock.GetElapsedTime(started).TotalMilliseconds, result.Message);
    }
}
