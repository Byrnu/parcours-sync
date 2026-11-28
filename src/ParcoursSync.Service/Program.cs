namespace ParcoursSync.Service;

/// <summary>Point d'entrée du service Parcours Sync.</summary>
public static class Program
{
    /// <summary>Démarre l’application depuis son point d’entrée exécutable.</summary>
    public static Task Main(string[] args) => ServiceBootstrap.Build(args).RunAsync();
}
