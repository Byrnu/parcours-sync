namespace ParcoursSync.Core.Domain;

/// <summary>Représentation d'une valeur absente dans le corps.</summary>
public enum NullHandling
{
    /// <summary>Retire du corps les colonnes contenant la valeur nulle.</summary>
    Omit,
    /// <summary>Inclut les colonnes nulles avec la valeur JSON nulle.</summary>
    Null,
}
