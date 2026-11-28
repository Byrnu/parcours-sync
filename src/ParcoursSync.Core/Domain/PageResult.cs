namespace ParcoursSync.Core.Domain;

/// <summary>Résultat paginé et nombre total d'éléments.</summary>
/// <param name="Items">Éléments de la page demandée dans l’ordre de tri.</param>
/// <param name="Total">Nombre de résultats correspondant aux filtres sur l’ensemble des pages.</param>
/// <typeparam name="T">Type d’élément retourné dans la page.</typeparam>
public sealed record PageResult<T>(IReadOnlyList<T> Items, int Total);
