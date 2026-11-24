namespace Estr.Ping.Contracts;

/// <summary>Request body of <c>ping.create</c>.</summary>
public sealed record CreatePingRequest(string Message);

/// <summary>Response of <c>ping.create</c>.</summary>
public sealed record PingCreated(Guid Id, string Message, DateTimeOffset CreatedAt);

/// <summary>Integration event <c>ping.created</c>, schema version 1.</summary>
public sealed record PingCreatedV1(Guid Id, string Tenant, DateTimeOffset CreatedAt)
{
    public const string Type = "ping.created";
    public const int SchemaVersion = 1;
}
