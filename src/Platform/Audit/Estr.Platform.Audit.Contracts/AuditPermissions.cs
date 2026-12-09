namespace Estr.Platform.Audit.Contracts;

/// <summary>Audit's permission codes (catalog rows seeded by migration 0005). Both are company-wide.</summary>
public static class AuditPermissions
{
    /// <summary>Read the whole tenant's audit log.</summary>
    public const string LogView = "audit.log.view";

    /// <summary>Run an integrity check of the audit chain and read past checks.</summary>
    public const string IntegrityVerify = "audit.integrity.verify";
}
