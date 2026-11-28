using System.Text;
using Markdig;

namespace ParcoursSync.Service;

/// <summary>Sert les articles d’aide intégrés au service.</summary>
internal static class HelpEndpoints
{
    /// <summary>Pipeline Markdown utilisé pour les documents d’aide embarqués.</summary>
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder().UsePipeTables().DisableHtml().Build();

    /// <summary>Sélectionne un article d’aide autorisé et retourne sa représentation HTML.</summary>
    public static async Task<IResult> ReadAsync(string topic, CancellationToken cancellationToken)
    {
        if (topic == "licences")
        {
            return Html("""
                <h1>Licences des bibliothèques</h1><ul>
                <li><a href="/lib/licenses/react-MIT.txt">React 18.3.1 — MIT</a></li>
                <li><a href="/lib/licenses/react-dom-MIT.txt">React DOM 18.3.1 — MIT</a></li>
                <li><a href="/lib/licenses/htm-Apache-2.0.txt">htm 3.1.1 — Apache 2.0</a></li>
                </ul>
                """);
        }

        var file = topic switch
        {
            "entra" or "entra.md" => "entra.md",
            "sets" or "format-des-sets.md" => "format-des-sets.md",
            "securite" or "securite.md" => "securite.md",
            "politique" => "SECURITY.md",
            _ => null,
        };
        if (file is null)
        {
            return ApiProblems.Missing("La page d'aide est introuvable.");
        }

        var content = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Help", file), cancellationToken);
        var body = Markdown.ToHtml(content, Pipeline).Replace("href=\"../SECURITY.md\"", "href=\"/api/help/politique\"", StringComparison.Ordinal);
        return Html(body);
    }

    /// <summary>Encadre le contenu rendu dans une page d’aide qui utilise la feuille de style locale.</summary>
    private static IResult Html(string body) => Results.Content(
        """
        <!doctype html><html lang="fr"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
        <title>Aide de Parcours Sync</title><link rel="stylesheet" href="/css/app.css"><body class="help-content">
        """ + body + "</body></html>", "text/html", Encoding.UTF8);
}
