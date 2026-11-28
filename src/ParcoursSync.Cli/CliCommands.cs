using System.Data.Common;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ParcoursSync.Core.Configuration;
using ParcoursSync.Core.Domain;
using ParcoursSync.Core.Engine;
using ParcoursSync.Core.Storage;

namespace ParcoursSync.Cli;

/// <summary>Implémente les commandes de la CLI et traduit leurs erreurs en codes de sortie.</summary>
internal sealed class CliCommands(TextWriter output, TextWriter errors)
{
    /// <summary>Options de sérialisation des résultats JSON de la CLI.</summary>
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    /// <summary>Écrit une définition initiale utilisable comme point de départ.</summary>
    public async Task<int> InitAsync(string file, CancellationToken cancellationToken)
    {
        var name = Path.GetFileNameWithoutExtension(file);
        var project = new Project
        {
            Id = Guid.NewGuid(),
            Name = name,
            Source = new SourceSettings { ConnectionString = "${SOURCE_CONNECTION}" },
            Target = new TargetSettings { BaseUrl = "https://parcours.exemple.org", ApiKey = "${PARCOURS_API_KEY}" },
        };
        await WriteProjectAsync(file, project, cancellationToken);
        await output.WriteLineAsync("Définition créée.");
        return 0;
    }

    /// <summary>Vérifie la définition et, si demandé, la correspondance entre ses chemins et le schéma source.</summary>
    public async Task<int> ValidateAsync(string file, bool offline, CliContext context, CancellationToken cancellationToken)
    {
        var project = await ReadProjectAsync(file, cancellationToken);
        if (!offline)
        {
            await using var services = context.Open();
            var findings = await services.GetRequiredService<ProjectInspector>().ValidateSourceAsync(project, cancellationToken);
            EnsureValid(findings);
        }

        await output.WriteLineAsync("Définition valide.");
        return 0;
    }

    /// <summary>Vérifie les connexions déclarées et écrit un résultat par cible.</summary>
    public async Task<int> TestConnectionAsync(string file, CliContext context, CancellationToken cancellationToken)
    {
        var project = await ReadProjectAsync(file, cancellationToken);
        await using var services = context.Open();
        var checks = await services.GetRequiredService<ProjectInspector>().TestConnectionsAsync(project, cancellationToken);
        foreach (var check in checks)
        {
            var result = check.Succeeded ? "connexion réussie" : check.Message ?? "connexion refusée";
            await output.WriteLineAsync($"{check.Target} — {result}");
        }

        return checks.All(check => check.Succeeded) ? 0 : 1;
    }

    /// <summary>Exécute la définition ou le projet du magasin et traduit son bilan en code de sortie.</summary>
    public async Task<int> RunAsync(
        string file, RunOptions options, bool json, CliContext context, CancellationToken cancellationToken)
    {
        var input = await ReadProjectAsync(file, cancellationToken);
        await using var services = context.Open();
        await MigrateAsync(services, cancellationToken);
        var projects = services.GetRequiredService<ProjectStore>();
        var project = await projects.SaveAsync(input, matchName: true, cancellationToken);
        var runner = services.GetRequiredService<SyncRunner>();
        var result = await runner.RunAsync(project, RunTrigger.Cli, options, null, cancellationToken);
        var sets = await services.GetRequiredService<SyncStore>().ListSetsAsync(result.Id, CancellationToken.None);
        if (json)
        {
            await output.WriteLineAsync(JsonSerializer.Serialize(new { run = result, sets }, Json));
        }
        else
        {
            await output.WriteLineAsync($"Exécution {result.Id} — {Label(result.Status)}");
            foreach (var set in sets)
            {
                await output.WriteLineAsync($"{set.Name} — {set.Counters.RowsRead} lues, {set.Counters.New} nouvelles, " +
                    $"{set.Counters.Changed} modifiées, {set.Counters.Removed} retirées, {set.Counters.Failed} en erreur");
            }
        }

        return ExitCode(result.Status);
    }

    /// <summary>Affiche l’historique du magasin, éventuellement limité à un projet.</summary>
    public async Task<int> RunsAsync(string? project, bool json, CliContext context, CancellationToken cancellationToken)
    {
        await using var services = context.Open();
        await MigrateAsync(services, cancellationToken);
        var projects = services.GetRequiredService<ProjectStore>();
        Guid? filter = project is null ? null : (await FindProjectAsync(projects, project, cancellationToken)).Id;
        var history = await services.GetRequiredService<SyncStore>()
            .ListRunsAsync(filter, null, null, null, 1, 50, cancellationToken);
        if (json)
        {
            await output.WriteLineAsync(JsonSerializer.Serialize(history, Json));
        }
        else
        {
            foreach (var run in history.Items)
            {
                await output.WriteLineAsync($"{run.StartedAt:u} {run.Id} {Label(run.Status)}");
            }
        }

        return 0;
    }

    /// <summary>Écrit une définition transférable avec les références de secrets autorisées.</summary>
    public async Task<int> ExportAsync(string name, string file, CliContext context, CancellationToken cancellationToken)
    {
        await using var services = context.Open();
        await MigrateAsync(services, cancellationToken);
        var project = await FindProjectAsync(services.GetRequiredService<ProjectStore>(), name, cancellationToken);
        await WriteProjectAsync(file, ProjectStore.Export(project), cancellationToken);
        await output.WriteLineAsync("Définition exportée.");
        return 0;
    }

    /// <summary>Valide une définition et l’enregistre dans le magasin.</summary>
    public async Task<int> ImportAsync(string file, CliContext context, CancellationToken cancellationToken)
    {
        var input = await ReadProjectAsync(file, cancellationToken);
        await using var services = context.Open();
        await MigrateAsync(services, cancellationToken);
        var project = await services.GetRequiredService<ProjectStore>().CreateAsync(input, cancellationToken);
        await output.WriteLineAsync($"Projet importé : {project.Id}");
        return 0;
    }

    /// <summary>Exécute une commande et transforme les erreurs attendues en messages et codes publics.</summary>
    public async Task<int> TryAsync(Func<Task<int>> operation)
    {
        try
        {
            return await operation();
        }
        catch (ProjectDefinitionException error)
        {
            foreach (var finding in error.Errors)
            {
                await errors.WriteLineAsync($"{finding.Path} — {finding.Message}");
            }

            return 1;
        }
        catch (ProjectNameTakenException error)
        {
            return await ErrorAsync(error.Message);
        }
        catch (RunInProgressException error)
        {
            return await ErrorAsync(error.Message);
        }
        catch (ProjectNotFoundException error)
        {
            return await ErrorAsync(error.Message);
        }
        catch (OperationCanceledException)
        {
            return await ErrorAsync("Opération annulée.");
        }
        catch (JsonException)
        {
            return await ErrorAsync("Le fichier de définition ne respecte pas le format JSON attendu.");
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            return await ErrorAsync("Impossible de lire ou de créer le fichier demandé.");
        }
        catch (Exception failure) when (failure is DbException or DbUpdateException or InvalidOperationException or ArgumentException or CryptographicException)
        {
            return await ErrorAsync("Impossible d'utiliser la configuration ou le magasin d'état.");
        }
    }

    /// <summary>Écrit un message d’erreur publiable et renvoie le code d’échec.</summary>
    public async Task<int> ErrorAsync(string message)
    {
        await errors.WriteLineAsync(message);
        return 1;
    }

    /// <summary>Lit une définition et rejette les entrées dont le format est invalide.</summary>
    private static async Task<Project> ReadProjectAsync(string file, CancellationToken cancellationToken)
    {
        var project = ProjectJson.Deserialize(await File.ReadAllTextAsync(file, cancellationToken));
        EnsureValid(ProjectValidator.Validate(project));
        return project;
    }

    /// <summary>Interrompt une commande si la définition contient des erreurs structurées.</summary>
    private static void EnsureValid(IReadOnlyList<DefinitionError> findings)
    {
        if (findings.Count != 0)
        {
            throw new ProjectDefinitionException(findings);
        }
    }

    /// <summary>Écrit la définition JSON à l’emplacement demandé.</summary>
    private static async Task WriteProjectAsync(string file, Project project, CancellationToken cancellationToken)
    {
        var pending = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(file))!, $"projet-{Guid.NewGuid():N}.tmp");
        try
        {
            await File.WriteAllTextAsync(pending, ProjectJson.Serialize(project), cancellationToken);
            File.Move(pending, file);
        }
        finally
        {
            File.Delete(pending);
        }
    }

    /// <summary>Met à niveau le schéma du magasin avant d’utiliser le contexte CLI.</summary>
    private static Task MigrateAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        services.GetRequiredService<StorageProviderFactory>().MigrateAsync(cancellationToken);

    /// <summary>Recherche le projet dans le magasin ou signale son absence.</summary>
    private static async Task<Project> FindProjectAsync(ProjectStore store, string value, CancellationToken cancellationToken)
    {
        var projects = await store.ListAsync(cancellationToken);
        return projects.FirstOrDefault(project => Guid.TryParse(value, out var id) && project.Id == id ||
            string.Equals(project.Name, value, StringComparison.OrdinalIgnoreCase)) ?? throw new ProjectNotFoundException();
    }

    /// <summary>Associe l’état terminal du run au code de sortie de la CLI.</summary>
    private static int ExitCode(RunStatus status) => status switch
    {
        RunStatus.Succeeded => 0,
        RunStatus.Partial => 2,
        _ => 1,
    };

    /// <summary>Associe un libellé français à l’état d’une exécution.</summary>
    private static string Label(RunStatus status) => status switch
    {
        RunStatus.Running => "en cours",
        RunStatus.Succeeded => "réussie",
        RunStatus.Partial => "partielle",
        RunStatus.Cancelled => "annulée",
        _ => "en échec",
    };
}
