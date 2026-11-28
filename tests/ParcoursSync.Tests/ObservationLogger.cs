using Microsoft.Extensions.Logging;

namespace ParcoursSync.Tests;

/// <summary>Capte les avertissements et erreurs attendus sans imposer de délai aux tests.</summary>
/// <typeparam name="T">Catégorie du service dont le journal est observé.</typeparam>
internal sealed class ObservationLogger<T> : ILogger<T>, ILoggerProvider
{
    /// <summary>Signal complété à la première erreur observée.</summary>
    public TaskCompletionSource<string> Error { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    /// <summary>Signal complété au premier avertissement observé.</summary>
    public TaskCompletionSource<string> Warning { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Accepte une portée sans créer de contexte additionnel pour le test.</summary>
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    /// <summary>Indique les niveaux que le faux journal peut recevoir.</summary>
    public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;

    /// <summary>Libère le signal correspondant au niveau du message observé.</summary>
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (logLevel >= LogLevel.Error)
        {
            Error.TrySetResult(formatter(state, exception));
        }
        else if (logLevel == LogLevel.Warning)
        {
            Warning.TrySetResult(formatter(state, exception));
        }
    }

    /// <summary>Retourne le faux journal servant de provider aux services de l’hôte.</summary>
    public ILogger CreateLogger(string categoryName) => this;

    /// <summary>Termine le cycle de vie du provider de test.</summary>
    public void Dispose() { }
}
