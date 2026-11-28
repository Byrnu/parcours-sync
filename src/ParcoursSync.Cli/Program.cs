namespace ParcoursSync.Cli;

/// <summary>Point d'entrée de Parcours Sync en mode ligne de commande.</summary>
public static class Program
{
    /// <summary>Démarre l’application depuis son point d’entrée exécutable.</summary>
    public static async Task<int> Main(string[] args)
    {
        System.Globalization.CultureInfo.CurrentUICulture = System.Globalization.CultureInfo.GetCultureInfo("fr-CA");
        return await CliApplication.InvokeAsync(args, Console.Out, Console.Error, CancellationToken.None);
    }
}
