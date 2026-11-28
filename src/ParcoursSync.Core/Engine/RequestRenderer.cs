using System.Data.SqlTypes;
using System.Globalization;
using System.Text.Json;
using ParcoursSync.Core.Configuration;
using ParcoursSync.Core.Domain;
using ParcoursSync.Core.Parcours;

namespace ParcoursSync.Core.Engine;

/// <summary>Transforme les colonnes en chemin et contenu JSON Parcours.</summary>
public static class RequestRenderer
{
    /// <summary>Réglages JSON utilisés pour rendre les valeurs du corps.</summary>
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Prépare le chemin et le corps HTTP correspondant à une ligne.</summary>
    public static ParcoursRequest Render(RequestTemplate template, RowSnapshot row)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(row);
        var method = template.Method.ToUpperInvariant();
        return new ParcoursRequest(method, RenderPath(template.Path, row),
            method == "DELETE" ? null : RenderBody(template, row));
    }

    /// <summary>Résout les paramètres du chemin avec les valeurs de la ligne, puis valide le chemin obtenu.</summary>
    public static string RenderPath(string path, RowSnapshot row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (ProjectValidator.ValidatePath(path).Count != 0)
        {
            throw new RequestRenderingException("path_invalid");
        }

        var values = row.Columns.ToDictionary(column => column.Name, column => column.Value, StringComparer.Ordinal);
        var rendered = ProjectValidator.Placeholders.Replace(path, placeholder =>
        {
            if (!values.TryGetValue(placeholder.Groups[1].Value, out var value))
            {
                throw new RequestRenderingException("path_unknown_column");
            }

            if (value is null or DBNull)
            {
                throw new RequestRenderingException("path_null");
            }

            return Uri.EscapeDataString(ScalarValue.CanonicalText(value));
        });
        if (rendered.Split('/').Skip(1).Any(segment => segment is "" or "." or ".."))
        {
            throw new RequestRenderingException("path_invalid");
        }

        return rendered;
    }

    /// <summary>Sérialise les colonnes sélectionnées selon les règles de clés, de valeurs nulles et de JSON.</summary>
    public static JsonElement RenderBody(RequestTemplate template, RowSnapshot row)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(row);
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            var excluded = template.BodyExclude.ToHashSet(StringComparer.Ordinal);
            var jsonColumns = template.JsonColumns.ToHashSet(StringComparer.Ordinal);
            foreach (var column in template.IdInBody ? row.Columns : row.Columns.Skip(1))
            {
                if (excluded.Contains(column.Name) ||
                    (column.Value is null or DBNull && template.NullHandling == NullHandling.Omit))
                {
                    continue;
                }

                writer.WritePropertyName(column.Name);
                if (jsonColumns.Contains(column.Name) && column.Value is not null and not DBNull)
                {
                    WriteJsonColumn(writer, column.Value);
                }
                else
                {
                    WriteValue(writer, column.Value);
                }
            }

            writer.WriteEndObject();
        }

        buffer.Position = 0;
        using var document = JsonDocument.Parse(buffer);
        return document.RootElement.Clone();
    }

    /// <summary>Groupe les corps individuels dans la propriété prévue par le contrat d’envoi en lots.</summary>
    public static ParcoursRequest RenderBatch(SyncSet set, IReadOnlyList<JsonElement> items) =>
        new(set.Request.Method.ToUpperInvariant(), set.Request.Path,
            JsonSerializer.SerializeToElement(new Dictionary<string, IReadOnlyList<JsonElement>>
            {
                [set.Batch?.ItemsProperty ?? "items"] = items,
            }, Json));

    /// <summary>Écrit une valeur scalaire avec le type JSON approprié.</summary>
    private static void WriteValue(Utf8JsonWriter writer, object? value)
    {
        switch (value)
        {
            case null or DBNull:
                writer.WriteNullValue();
                break;
            case TimeOnly time:
                writer.WriteStringValue(time.ToString("HH:mm", CultureInfo.InvariantCulture));
                break;
            case SqlDecimal number:
                writer.WriteRawValue(ScalarValue.CanonicalText(number));
                break;
            default:
                JsonSerializer.Serialize(writer, value, Json);
                break;
        }
    }

    /// <summary>Interprète le texte d’une colonne comme un document JSON et écrit sa valeur structurée.</summary>
    private static void WriteJsonColumn(Utf8JsonWriter writer, object value)
    {
        if (value is not string text)
        {
            throw new RequestRenderingException("body_invalid_json");
        }

        try
        {
            using var document = JsonDocument.Parse(text);
            document.RootElement.WriteTo(writer);
        }
        catch (JsonException)
        {
            throw new RequestRenderingException("body_invalid_json");
        }
    }
}
