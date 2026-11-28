namespace ParcoursSync.Core.Engine;

/// <summary>Une colonne empêche de construire un appel de ligne valide.</summary>
public sealed class RequestRenderingException(string code)
    : InvalidOperationException("La ligne ne permet pas de construire l'appel Parcours.")
{
    /// <summary>Code stable utilisé pour classer l’erreur de rendu.</summary>
    public string Code { get; } = code;
}
