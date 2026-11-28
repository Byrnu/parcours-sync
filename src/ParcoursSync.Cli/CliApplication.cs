using System.CommandLine;
using ParcoursSync.Core.Domain;

namespace ParcoursSync.Cli;

/// <summary>Décrit les commandes et les options publiques de la CLI.</summary>
public static class CliApplication
{
    /// <summary>Analyse les arguments et exécute la commande avec les flux et le jeton fournis.</summary>
    /// <param name="args">Arguments de la commande.</param>
    /// <param name="output">Destination des résultats de la commande.</param>
    /// <param name="error">Destination des messages d’erreur publiables.</param>
    /// <param name="cancellationToken">Signal d’annulation de la commande.</param>
    /// <returns>Code de sortie produit par la commande.</returns>
    public static Task<int> InvokeAsync(string[] args, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        var app = new CliCommands(output, error);
        var root = new RootCommand("Synchronise une source SQL Server vers l'API publique de Parcours.");
        var storage = new Option<string?>("--storage")
        {
            Description = "Chaîne du magasin ou référence à une variable d'environnement.",
            Recursive = true,
        };
        var dataPath = new Option<string?>("--data-path") { Description = "Dossier de données local.", Recursive = true };
        root.Options.Add(storage);
        root.Options.Add(dataPath);

        var file = new Argument<string>("fichier") { Description = "Fichier de définition JSON." };
        var name = new Argument<string>("projet") { Description = "Nom ou identifiant du projet enregistré." };
        var full = new Option<bool>("--full") { Description = "Renvoie toutes les lignes présentes." };
        var dryRun = new Option<bool>("--dry-run") { Description = "Simule un run sans appeler Parcours." };
        var json = new Option<bool>("--json") { Description = "Affiche le résultat en JSON." };
        var offline = new Option<bool>("--offline") { Description = "Valide la structure sans ouvrir la source." };
        var projectFilter = new Option<string?>("--project") { Description = "Limite l'historique à un projet." };

        root.Subcommands.Add(Create("init", "Crée un fichier de définition.", [file], [],
            (parse, token) => app.InitAsync(parse.GetRequiredValue(file), token)));
        root.Subcommands.Add(Create("validate", "Valide la définition et les colonnes.", [file], [offline],
            (parse, token) => app.ValidateAsync(parse.GetRequiredValue(file), parse.GetValue(offline), Context(parse), token)));
        root.Subcommands.Add(Create("test-connection", "Teste la source et l'API Parcours.", [file], [],
            (parse, token) => app.TestConnectionAsync(parse.GetRequiredValue(file), Context(parse), token)));
        root.Subcommands.Add(Create("run", "Exécute une synchronisation.", [file], [full, dryRun, json],
            (parse, token) => app.RunAsync(parse.GetRequiredValue(file),
                new RunOptions(parse.GetValue(full), parse.GetValue(dryRun)), parse.GetValue(json), Context(parse), token)));
        root.Subcommands.Add(Create("runs", "Consulte les dernières exécutions.", [], [json, projectFilter],
            (parse, token) => app.RunsAsync(parse.GetValue(projectFilter), parse.GetValue(json), Context(parse), token)));
        root.Subcommands.Add(Create("export", "Exporte une définition sans ses secrets.", [name, file], [],
            (parse, token) => app.ExportAsync(parse.GetRequiredValue(name), parse.GetRequiredValue(file), Context(parse), token)));
        root.Subcommands.Add(Create("import", "Enregistre une nouvelle définition.", [file], [],
            (parse, token) => app.ImportAsync(parse.GetRequiredValue(file), Context(parse), token)));

        var parsed = root.Parse(args);
        if (parsed.Errors.Count != 0)
        {
            return app.ErrorAsync("Arguments invalides. Consultez --help.");
        }

        return parsed.InvokeAsync(new InvocationConfiguration
        {
            Output = output,
            Error = error,
            EnableDefaultExceptionHandler = false,
        }, cancellationToken);

        CliContext Context(ParseResult parse) => new(parse.GetValue(storage), parse.GetValue(dataPath));

        Command Create(
            string commandName, string description, Argument[] arguments, Option[] options,
            Func<ParseResult, CancellationToken, Task<int>> execute)
        {
            var command = new Command(commandName, description);
            foreach (var argument in arguments)
            {
                command.Arguments.Add(argument);
            }

            foreach (var option in options)
            {
                command.Options.Add(option);
            }

            command.SetAction((parse, token) => app.TryAsync(() => execute(parse, token)));
            return command;
        }
    }
}
