namespace Estr.Kernel;

/// <summary>Who is acting, for which tenant. Built by the host from the authenticated request.</summary>
public interface ICommandContext
{
    TenantId Tenant { get; }

    /// <summary>The real actor (user id, device id, or service name).</summary>
    string Actor { get; }

    /// <summary>Set when the actor works under someone else's delegation; audit records both.</summary>
    string? OnBehalfOf { get; }

    string CorrelationId { get; }

    /// <summary>The session the request came in on, when there is one; audit lines carry it (who, from which device and address).</summary>
    Guid? SessionId => null;
}
