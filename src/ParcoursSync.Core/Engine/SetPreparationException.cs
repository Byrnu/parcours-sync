namespace ParcoursSync.Core.Engine;

/// <summary>Signale un défaut détecté avant que le set puisse effectuer des écritures.</summary>
internal sealed class SetPreparationException(string code)
    : InvalidOperationException("La préparation du set a échoué.")
{
    /// <summary>Code stable du défaut détecté lors de la préparation.</summary>
    public string Code { get; } = code;
}
