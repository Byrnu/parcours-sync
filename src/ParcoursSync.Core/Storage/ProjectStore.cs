using System.Text;
using Microsoft.EntityFrameworkCore;
using ParcoursSync.Core.Configuration;
using ParcoursSync.Core.Domain;
using ParcoursSync.Core.Security;

namespace ParcoursSync.Core.Storage;

/// <summary>Persiste les définitions et protège leurs secrets avant l'écriture.</summary>
public sealed class ProjectStore(StorageProviderFactory factory, ISecretProtector protector, TimeProvider clock)
{
    /// <summary>Relit les projets du magasin par nom, avec leurs paramètres réservés aux usages internes.</summary>
    public async Task<IReadOnlyList<Project>> ListAsync(CancellationToken cancellationToken)
    {
        await using var database = factory.CreateContext();
        var projects = await database.Projects.AsNoTracking().OrderBy(project => project.Name)
            .Select(project => project.Definition).ToListAsync(cancellationToken);
        return projects.Select(Decode).ToArray();
    }

    /// <summary>Relit une définition par identifiant ou retourne une valeur nulle si elle est absente.</summary>
    public async Task<Project?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var database = factory.CreateContext();
        var definition = await database.Projects.AsNoTracking().Where(project => project.Id == id)
            .Select(project => project.Definition).SingleOrDefaultAsync(cancellationToken);
        return definition is null ? null : Decode(definition);
    }

    /// <summary>Crée ou met à jour une définition en protégeant les secrets et en invalidant les empreintes obsolètes.</summary>
    /// <param name="input">Définition reçue, éventuellement avec des secrets masqués.</param>
    /// <param name="matchName">Permet de retrouver une définition existante par son nom si aucun identifiant n’est fourni.</param>
    /// <param name="cancellationToken">Signal d’annulation de la transaction.</param>
    /// <returns>Définition enregistrée avec ses identifiants de projet et de sets.</returns>
    public Task<Project> SaveAsync(Project input, bool matchName, CancellationToken cancellationToken) =>
        SaveAsync(input, matchName, createOnly: false, cancellationToken);

    /// <summary>Ajoute un projet en exigeant que son identité et son nom soient disponibles.</summary>
    public Task<Project> CreateAsync(Project input, CancellationToken cancellationToken) =>
        SaveAsync(input, matchName: false, createOnly: true, cancellationToken);

    /// <summary>Crée ou met à jour une définition en protégeant les secrets et en invalidant les empreintes obsolètes.</summary>
    /// <param name="input">Définition reçue, éventuellement avec des secrets masqués.</param>
    /// <param name="matchName">Permet de retrouver une définition existante par son nom si aucun identifiant n’est fourni.</param>
    /// <param name="cancellationToken">Signal d’annulation de la transaction.</param>
    /// <returns>Définition enregistrée avec ses identifiants de projet et de sets.</returns>
    /// <param name="createOnly">Refuse une définition déjà enregistrée sous cette identité.</param>
    private async Task<Project> SaveAsync(Project input, bool matchName, bool createOnly, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var normalizedName = input.Name.Trim().Normalize(NormalizationForm.FormC);
        var nameKey = normalizedName.ToUpperInvariant();
        if (nameKey.Length is < 1 or > 200)
        {
            throw new ProjectDefinitionException([new("$.name", "invalid_name", "Le nom doit contenir de 1 à 200 caractères.")]);
        }

        await using var database = factory.CreateContext();
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var entity = input.Id != Guid.Empty
            ? await database.Projects.SingleOrDefaultAsync(project => project.Id == input.Id, cancellationToken)
            : null;
        var byName = await database.Projects.SingleOrDefaultAsync(project => project.NameKey == nameKey, cancellationToken);
        entity ??= matchName && input.Id == Guid.Empty ? byName : null;
        if ((byName is not null && byName.Id != entity?.Id) || (createOnly && entity is not null))
        {
            throw new ProjectNameTakenException();
        }

        var previous = entity is null ? null : Decode(entity.Definition);
        var prepared = Prepare(input with { Name = normalizedName }, previous);
        var errors = ProjectValidator.Validate(prepared, allowMissingSecrets: !prepared.Enabled);
        if (errors.Count != 0)
        {
            throw new ProjectDefinitionException(errors);
        }

        if (entity is null)
        {
            entity = new ProjectEntity { Id = prepared.Id, CreatedTicks = clock.GetUtcNow().UtcTicks };
            database.Projects.Add(entity);
        }
        else
        {
            await EnsureIdleAsync(database, prepared.Id, cancellationToken);
            await InvalidateStatesAsync(database, previous!, prepared, cancellationToken);
        }

        entity.Name = prepared.Name;
        entity.NameKey = nameKey;
        entity.Enabled = prepared.Enabled;
        entity.Cron = prepared.Schedule?.Cron;
        entity.TimeZone = prepared.Schedule?.TimeZone;
        entity.Version = prepared.Version;
        entity.Definition = Encode(prepared);
        entity.UpdatedTicks = clock.GetUtcNow().UtcTicks;
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return prepared;
    }

    /// <summary>Supprime le projet et ses données liées après avoir vérifié qu’il est inactif.</summary>
    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var database = factory.CreateContext();
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        await EnsureIdleAsync(database, id, cancellationToken);
        var removed = await database.Projects.Where(project => project.Id == id).ExecuteDeleteAsync(cancellationToken) != 0;
        await transaction.CommitAsync(cancellationToken);
        return removed;
    }

    /// <summary>Construit une définition transférable qui garde les références de variables d’environnement.</summary>
    public static Project Export(Project project)
    {
        ArgumentNullException.ThrowIfNull(project);
        return project with
        {
            Source = project.Source with { ConnectionString = SecretReference.Export(project.Source.ConnectionString) },
            Target = project.Target with { ApiKey = SecretReference.Export(project.Target.ApiKey) },
        };
    }

    /// <summary>Conserve l’identité et les secrets masqués lors d’une mise à jour.</summary>
    private static Project Prepare(Project input, Project? previous)
    {
        var previousSets = previous?.Sets.ToDictionary(set => set.Name, StringComparer.OrdinalIgnoreCase);
        return input with
        {
            Id = previous?.Id ?? (input.Id == Guid.Empty ? Guid.NewGuid() : input.Id),
            Source = input.Source with
            {
                ConnectionString = PreserveSecret(input.Source.ConnectionString, previous?.Source.ConnectionString),
            },
            Target = input.Target with { ApiKey = PreserveSecret(input.Target.ApiKey, previous?.Target.ApiKey) },
            Sets = input.Sets.Select(set => set is null || set.Id != Guid.Empty
                ? set!
                : set with { Id = previousSets?.GetValueOrDefault(set.Name)?.Id ?? Guid.NewGuid() }).ToArray(),
        };
    }

    /// <summary>Résout le marqueur de masque en sa valeur précédente, si elle existe.</summary>
    private static string PreserveSecret(string input, string? previous) =>
        input == SecretReference.Mask ? previous ?? string.Empty : input;

    /// <summary>Refuse une mutation de projet lorsqu’une exécution active le réserve.</summary>
    private static async Task EnsureIdleAsync(SyncDbContext database, Guid projectId, CancellationToken cancellationToken)
    {
        if (await database.Runs.AnyAsync(run => run.ProjectId == projectId && run.EndedTicks == null, cancellationToken))
        {
            throw new RunInProgressException();
        }
    }

    /// <summary>Sérialise la définition après protection des secrets.</summary>
    private string Encode(Project project) => ProjectJson.Serialize(project with
    {
        Source = project.Source with { ConnectionString = protector.Protect(project.Source.ConnectionString) },
        Target = project.Target with { ApiKey = protector.Protect(project.Target.ApiKey) },
    });

    /// <summary>Relit une définition et récupère les secrets nécessaires à son usage interne.</summary>
    private Project Decode(string definition)
    {
        var project = ProjectJson.Deserialize(definition);
        return project with
        {
            Source = project.Source with { ConnectionString = protector.Unprotect(project.Source.ConnectionString) },
            Target = project.Target with { ApiKey = protector.Unprotect(project.Target.ApiKey) },
        };
    }

    /// <summary>Retire les états incompatibles avec la nouvelle définition et efface les valeurs qui ne sont plus requises.</summary>
    private static async Task InvalidateStatesAsync(
        SyncDbContext database,
        Project previous,
        Project current,
        CancellationToken cancellationToken)
    {
        var states = database.RowStates.Where(state => state.ProjectId == current.Id);
        if (previous.Target.BaseUrl != current.Target.BaseUrl ||
            previous.Source.ConnectionString != current.Source.ConnectionString)
        {
            await states.ExecuteDeleteAsync(cancellationToken);
            return;
        }

        var currentSets = current.Sets.ToDictionary(set => set.Id);
        foreach (var prior in previous.Sets)
        {
            if (!currentSets.TryGetValue(prior.Id, out var next) || InvalidatesFingerprint(prior, next))
            {
                await states.Where(state => state.SetId == prior.Id).ExecuteDeleteAsync(cancellationToken);
            }
            else if (prior.StoreValues && !next.StoreValues)
            {
                await states.Where(state => state.SetId == prior.Id)
                    .ExecuteUpdateAsync(update => update.SetProperty(state => state.ProtectedValues, (string?)null), cancellationToken);
            }
        }
    }

    /// <summary>Identifie les changements de gabarit qui rendent l’état des lignes inutilisable.</summary>
    private static bool InvalidatesFingerprint(SyncSet prior, SyncSet next) =>
        prior.Mode != next.Mode || prior.OnMissing != next.OnMissing || prior.DeleteRequest != next.DeleteRequest ||
        prior.Request.Method != next.Request.Method || prior.Request.Path != next.Request.Path ||
        prior.Request.IdInBody != next.Request.IdInBody || prior.Request.NullHandling != next.Request.NullHandling ||
        !prior.Request.BodyExclude.SequenceEqual(next.Request.BodyExclude, StringComparer.Ordinal) ||
        !prior.Request.JsonColumns.SequenceEqual(next.Request.JsonColumns, StringComparer.Ordinal) ||
        prior.Batch?.ItemsProperty != next.Batch?.ItemsProperty;
}
