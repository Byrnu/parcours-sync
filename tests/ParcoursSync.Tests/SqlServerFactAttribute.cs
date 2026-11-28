namespace ParcoursSync.Tests;

/// <summary>Conditionne un test d’intégration à la présence du SQL Server de test.</summary>
public sealed class SqlServerFactAttribute : FactAttribute
{
    /// <summary>Marque le test comme ignoré si la chaîne de connexion de test est absente.</summary>
    public SqlServerFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("PARCOURS_SYNC_TEST_SQLSERVER")))
        {
            Skip = "Un serveur de test SQL Server est requis.";
        }
    }
}
