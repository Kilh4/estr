namespace Estr.Application;

/// <summary>
/// Who runs a command, for which tenant, and under which idempotency key.
/// Every command handler receives one; there is no command without a tenant (constitution 9).
/// </summary>
public sealed record CommandContext
{
    public CommandContext(string tenant, string actor, string onBehalfOf, IdempotencyKey idempotencyKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenant);
        ArgumentException.ThrowIfNullOrWhiteSpace(actor);
        ArgumentException.ThrowIfNullOrWhiteSpace(onBehalfOf);
        Tenant = tenant;
        Actor = actor;
        OnBehalfOf = onBehalfOf;
        IdempotencyKey = idempotencyKey;
    }

    public string Tenant { get; }

    /// <summary>The real person or device that sent the request.</summary>
    public string Actor { get; }

    /// <summary>The user the actor works for (delegation); equals <see cref="Actor"/> when acting for oneself.</summary>
    public string OnBehalfOf { get; }

    public IdempotencyKey IdempotencyKey { get; }
}
