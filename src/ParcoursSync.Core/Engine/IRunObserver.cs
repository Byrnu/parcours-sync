namespace ParcoursSync.Core.Engine;

/// <summary>Reçoit les événements après leur enregistrement.</summary>
public interface IRunObserver
{
    /// <summary>Reçoit un événement au cours d’une exécution afin de diffuser sa progression.</summary>
    Task OnEventAsync(RunEvent update, CancellationToken cancellationToken);
}
