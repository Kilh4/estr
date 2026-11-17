using Estr.Application;

namespace Estr.Platform.Organization.Contracts;

/// <summary>Organization's permission codes (catalog rows seeded by migration 0004, the first with a catalog).</summary>
public static class OrganizationPermissions
{
    /// <summary>Create units under a unit, move, close, and link them to a legal entity. Granted over a unit.</summary>
    public const string StructureManage = "organization.structure.manage";

    /// <summary>Register legal entities. Company-wide.</summary>
    public const string LegalEntityManage = "organization.legal_entity.manage";
}

/// <summary>A legal entity was registered. Schema version 1.</summary>
public sealed record LegalEntityCreatedV1(Guid LegalEntityId, string Code, string Name, string? VatNumber) : IIntegrationEvent
{
    public string EventType => "organization.legal_entity.created";

    public int SchemaVersion => 1;
}

/// <summary>A unit joined the administrative tree. Kind is head_office, directorate, project or department. Schema version 1.</summary>
public sealed record OrgUnitCreatedV1(Guid UnitId, string Code, string Kind, Guid ParentId, string? FunctionCode) : IIntegrationEvent
{
    public string EventType => "organization.unit.created";

    public int SchemaVersion => 1;
}

/// <summary>A unit and everything under it moved to another parent. Schema version 1.</summary>
public sealed record OrgUnitMovedV1(Guid UnitId, Guid FromParentId, Guid ToParentId) : IIntegrationEvent
{
    public string EventType => "organization.unit.moved";

    public int SchemaVersion => 1;
}

/// <summary>A unit was closed; it keeps its history and takes no new children. Schema version 1.</summary>
public sealed record OrgUnitClosedV1(Guid UnitId) : IIntegrationEvent
{
    public string EventType => "organization.unit.closed";

    public int SchemaVersion => 1;
}

/// <summary>A unit's own legal entity changed; null means it now inherits from its parent. Schema version 1.</summary>
public sealed record OrgUnitLegalEntitySetV1(Guid UnitId, Guid? LegalEntityId) : IIntegrationEvent
{
    public string EventType => "organization.unit.legal_entity_set";

    public int SchemaVersion => 1;
}
