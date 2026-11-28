using System.Text.Json;
using System.Text.Json.Serialization;
using ParcoursSync.Core.Domain;

namespace ParcoursSync.Core.Configuration;

/// <summary>Lecture et écriture du format de projet versionné.</summary>
public static class ProjectJson
{
    /// <summary>Options partagées de la définition JSON, dont la casse des noms et des énumérations.</summary>
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        RespectNullableAnnotations = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    /// <summary>Charge une définition depuis son format d’échange.</summary>
    public static Project Deserialize(string json) =>
        JsonSerializer.Deserialize<Project>(json, Options) ?? throw new JsonException("La définition est vide.");

    /// <summary>Produit le document d’échange en conservant l’ordre des sets.</summary>
    public static string Serialize(Project project)
    {
        ArgumentNullException.ThrowIfNull(project);
        return JsonSerializer.Serialize(project, Options);
    }
}
