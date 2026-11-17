using Estr.Application;

namespace Estr.Platform.Diagnostics.Contracts;

/// <summary>Published through the outbox when a ping is created. Schema version 1.</summary>
public sealed record PingCreatedV1(Guid PingId, string Message, DateTime CreatedAt) : IIntegrationEvent
{
    public string EventType => "diagnostics.ping.created";

    public int SchemaVersion => 1;
}
