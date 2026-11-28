using System.Text.RegularExpressions;
using ParcoursSync.Core.Domain;

namespace ParcoursSync.Core.Configuration;

/// <summary>Validation de la structure d'un projet et du schéma fourni par sa source.</summary>
public static partial class ProjectValidator
{
    /// <summary>Valide la structure du projet et regroupe les erreurs par champ.</summary>
    public static IReadOnlyList<DefinitionError> Validate(Project project, bool allowMissingSecrets = false)
    {
        ArgumentNullException.ThrowIfNull(project);
        var errors = new List<DefinitionError>();
        if (project.Version != 1)
        {
            errors.Add(new("$.version", "unsupported_version", "La version du format est inconnue."));
        }

        if (string.IsNullOrWhiteSpace(project.Name))
        {
            errors.Add(Required("$.name"));
        }

        if (!allowMissingSecrets && string.IsNullOrWhiteSpace(project.Source.ConnectionString))
        {
            errors.Add(Required("$.source.connectionString"));
        }

        if (project.Source.CommandTimeoutSeconds <= 0)
        {
            errors.Add(new("$.source.commandTimeoutSeconds", "invalid_timeout", "Le délai doit être positif."));
        }

        ValidateTarget(project.Target, allowMissingSecrets, errors);
        ValidateSchedule(project.Schedule, errors);
        ValidateSets(project.Sets, errors);
        return errors;
    }

    /// <summary>Vérifie les noms de colonnes et les paramètres de chemin utilisés par le set.</summary>
    public static IReadOnlyList<DefinitionError> ValidateColumns(SyncSet set, IReadOnlyList<string> columns)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(columns);
        var errors = new List<DefinitionError>();
        if (columns.Count == 0 || columns.Any(string.IsNullOrWhiteSpace))
        {
            errors.Add(new("$.sql", "invalid_columns", "La source doit fournir des colonnes nommées, dont la clé."));
        }

        var available = columns.ToHashSet(StringComparer.Ordinal);
        if (available.Count != columns.Count)
        {
            errors.Add(new("$.sql", "duplicate_column", "Les noms de colonnes doivent être uniques."));
        }

        ValidatePlaceholders(set.Request.Path, "$.request.path", available, errors);
        if (set.Request.JsonColumns.Any(column => !available.Contains(column)))
        {
            errors.Add(new("$.request.jsonColumns", "body_unknown_column", "Une colonne JSON est introuvable dans la source."));
        }

        if (set.DeleteRequest is not null)
        {
            ValidatePlaceholders(set.DeleteRequest.Path, "$.deleteRequest.path", available, errors);
        }

        return errors;
    }

    /// <summary>Signale un chemin hors de l’API autorisée ou contenant un segment non admis.</summary>
    public static IReadOnlyList<DefinitionError> ValidatePath(string path) => ValidatePath(path, "$.request.path");

    /// <summary>Énumère les noms de colonnes référencées par un chemin.</summary>
    internal static Regex Placeholders => PlaceholderPattern();

    /// <summary>Signale un chemin hors de l’API autorisée ou contenant un segment non admis.</summary>
    private static IReadOnlyList<DefinitionError> ValidatePath(string path, string field)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return [Required(field)];
        }

        var literal = PlaceholderPattern().Replace(path, "parametre");
        if (!literal.StartsWith("/api/v1/", StringComparison.Ordinal) ||
            !LiteralPathPattern().IsMatch(literal) ||
            literal.Split('/').Skip(1).Any(segment => segment is "" or "." or ".."))
        {
            return [new(field, "path_invalid", "Le chemin doit désigner une route relative sous /api/v1/.")];
        }

        return [];
    }

    /// <summary>Vérifie l’origine, la présence de la clé et les limites du débit.</summary>
    private static void ValidateTarget(TargetSettings target, bool allowMissingSecrets, List<DefinitionError> errors)
    {
        if (!Uri.TryCreate(target.BaseUrl, UriKind.Absolute, out var url) ||
            (url.Scheme != Uri.UriSchemeHttps && !(url.Scheme == Uri.UriSchemeHttp && url.IsLoopback)) ||
            !string.IsNullOrEmpty(url.UserInfo) || url.AbsolutePath != "/" ||
            !string.IsNullOrEmpty(url.Query) || !string.IsNullOrEmpty(url.Fragment))
        {
            errors.Add(new("$.target.baseUrl", "invalid_base_url", "Indiquez l'origine HTTPS de Parcours."));
        }

        if (!allowMissingSecrets && string.IsNullOrWhiteSpace(target.ApiKey))
        {
            errors.Add(Required("$.target.apiKey"));
        }

        if (target.RequestsPerMinute is < 1 or > 600)
        {
            errors.Add(new("$.target.requestsPerMinute", "invalid_request_limit", "Le plafond doit être entre 1 et 600."));
        }
    }

    /// <summary>Vérifie le fuseau et la syntaxe de l’expression CRON.</summary>
    private static void ValidateSchedule(ScheduleSettings? schedule, List<DefinitionError> errors)
    {
        if (schedule is null)
        {
            return;
        }

        if (schedule.Cron is not null && schedule.Cron.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length is not (5 or 6))
        {
            errors.Add(new("$.schedule.cron", "invalid_cron", "L'horaire CRON doit contenir cinq ou six champs."));
        }

        if (string.IsNullOrWhiteSpace(schedule.TimeZone) ||
            !TimeZoneInfo.TryFindSystemTimeZoneById(schedule.TimeZone, out _))
        {
            errors.Add(new("$.schedule.timeZone", "invalid_time_zone", "Le fuseau horaire est inconnu."));
        }
    }

    /// <summary>Valide chaque set et détermine les noms ou identifiants en conflit.</summary>
    private static void ValidateSets(IReadOnlyList<SyncSet> sets, List<DefinitionError> errors)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var ids = new HashSet<Guid>();
        for (var index = 0; index < sets.Count; index++)
        {
            var set = sets[index];
            var path = $"$.sets[{index}]";
            if (set is null)
            {
                errors.Add(Required(path));
                continue;
            }

            if (string.IsNullOrWhiteSpace(set.Name))
            {
                errors.Add(Required($"{path}.name"));
            }
            else if (!names.Add(set.Name))
            {
                errors.Add(new($"{path}.name", "duplicate_name", "Le nom de set doit être unique."));
            }

            if (set.Id != Guid.Empty && !ids.Add(set.Id))
            {
                errors.Add(new($"{path}.id", "duplicate_id", "L'identifiant de set doit être unique."));
            }

            ValidateSet(set, path, errors);
        }
    }

    /// <summary>Valide les champs et assure la cohérence des modes, des demandes et de la politique de disparition.</summary>
    private static void ValidateSet(SyncSet set, string path, List<DefinitionError> errors)
    {
        if (string.IsNullOrWhiteSpace(set.Sql))
        {
            errors.Add(Required($"{path}.sql"));
        }

        errors.AddRange(ValidatePath(set.Request.Path, $"{path}.request.path"));
        if (set.Request.Method.ToUpperInvariant() is not ("PUT" or "POST" or "PATCH" or "DELETE"))
        {
            errors.Add(new($"{path}.request.method", "invalid_method", "La méthode HTTP d'écriture est inconnue."));
        }

        if (set.Mode == SyncMode.Batch)
        {
            ValidateBatch(set, path, errors);
        }

        if (set.OnMissing == MissingBehavior.Delete)
        {
            if (set.DeleteRequest is null)
            {
                errors.Add(Required($"{path}.deleteRequest"));
            }
            else
            {
                errors.AddRange(ValidatePath(set.DeleteRequest.Path, $"{path}.deleteRequest.path"));
                if (!string.Equals(set.DeleteRequest.Method, "DELETE", StringComparison.OrdinalIgnoreCase))
                {
                    errors.Add(new($"{path}.deleteRequest.method", "invalid_method", "Utilisez la méthode DELETE."));
                }
            }
        }
    }

    /// <summary>Valide les limites et le gabarit permis par l’envoi en lots.</summary>
    private static void ValidateBatch(SyncSet set, string path, List<DefinitionError> errors)
    {
        var batch = set.Batch ?? new BatchSettings();
        if (batch.Size is < 1 or > 1000)
        {
            errors.Add(new($"{path}.batch.size", "invalid_batch_size", "Un lot doit contenir entre 1 et 1 000 lignes."));
        }

        if (string.IsNullOrWhiteSpace(batch.ItemsProperty))
        {
            errors.Add(Required($"{path}.batch.itemsProperty"));
        }

        if (set.OnMissing == MissingBehavior.Delete)
        {
            errors.Add(new($"{path}.onMissing", "batch_delete", "La suppression est réservée au mode ligne."));
        }

        if (PlaceholderPattern().IsMatch(set.Request.Path))
        {
            errors.Add(new($"{path}.request.path", "batch_path", "Le chemin de lot doit être identique pour toutes les lignes."));
        }
    }

    /// <summary>Signale les paramètres sans colonne correspondante dans le schéma source.</summary>
    private static void ValidatePlaceholders(
        string path,
        string field,
        HashSet<string> columns,
        List<DefinitionError> errors)
    {
        foreach (Match token in PlaceholderPattern().Matches(path))
        {
            if (!columns.Contains(token.Groups[1].Value))
            {
                errors.Add(new(field, "path_unknown_column", "Le chemin référence une colonne introuvable."));
            }
        }
    }

    /// <summary>Ajoute une erreur sur une chaîne obligatoire laissée vide.</summary>
    private static DefinitionError Required(string path) => new(path, "required", "Le champ est obligatoire.");

    /// <summary>Reconnaît les noms de colonnes encadrés d’accolades.</summary>
    [GeneratedRegex(@"\{([^{}\/\\?#%]+)\}", RegexOptions.CultureInvariant)]
    private static partial Regex PlaceholderPattern();

    /// <summary>Définit les caractères littéraux permis dans le chemin de l’API.</summary>
    [GeneratedRegex(@"\A[a-zA-Z0-9._~/-]+\z", RegexOptions.CultureInvariant)]
    private static partial Regex LiteralPathPattern();
}
