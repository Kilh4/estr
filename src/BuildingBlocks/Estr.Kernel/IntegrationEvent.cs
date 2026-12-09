namespace Estr.Kernel;

/// <summary>An event other modules or the outside world may receive. Carried by the outbox only.</summary>
public interface IIntegrationEvent
{
    string EventType { get; }

    int SchemaVersion { get; }
}
