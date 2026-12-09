using Estr.Contracts.Abstractions;
using Estr.Kernel;
using Estr.Platform.Access.Contracts;
using Estr.Platform.Workflow.Domain;

namespace Estr.Platform.Workflow.Application;

public sealed record RouteRow(Guid Id, string DocumentType, Guid ScopeUnitId, string Name, DateTimeOffset CreatedAt, string CreatedBy, Guid? OwnerUserId, string ScopeUnitName = "");

/// <summary>An item of the exceptions list (constitution 17): work that cannot finish on its own, with an owner and a due time.</summary>
public sealed record ExceptionRow(
    Guid Id, string Kind, string SubjectType, Guid SubjectId, int? StepNo, string Title, string Detail, Guid? OwnerUserId, DateTimeOffset DueAt,
    string Status, DateTimeOffset RaisedAt, DateTimeOffset? ResolvedAt, string? ResolvedBy, string? Resolution);

public sealed record RouteVersionRow(Guid RouteId, int Version, DateTimeOffset EffectiveFrom, string Note, DateTimeOffset CreatedAt, string CreatedBy, IReadOnlyList<RouteStep> Steps);

/// <summary>The route and version that apply to a request: the nearest route up the tree, its latest version in force.</summary>
public sealed record AppliedRoute(Guid RouteId, string Name, int Version, IReadOnlyList<RouteStep> Steps, Guid? OwnerUserId);

public sealed record RequestRow(
    Guid Id, string DocumentType, Guid DocumentId, string DocumentRef, Guid UnitId, Money Amount, Guid RequestedBy,
    DateTimeOffset RequestedAt, Guid RouteId, int RouteVersion, string Status, DateTimeOffset? DecidedAt, Money? ApprovedAmount)
{
    // No optional Money parameter (ESTR0001): a request that is not decided yet has no approved amount.
    public RequestRow(Guid id, string documentType, Guid documentId, string documentRef, Guid unitId, Money amount, Guid requestedBy,
        DateTimeOffset requestedAt, Guid routeId, int routeVersion, string status, DateTimeOffset? decidedAt)
        : this(id, documentType, documentId, documentRef, unitId, amount, requestedBy, requestedAt, routeId, routeVersion, status, decidedAt, null)
    {
    }
}

/// <summary>
/// The keyset position of an inbox page: the (requested_at, id) of the last request returned. The next page starts strictly
/// after it, in the same order, so a request sent meanwhile is neither skipped nor repeated. On the wire it is an opaque token.
/// </summary>
public sealed record InboxCursor(DateTimeOffset RequestedAt, Guid Id)
{
    private const string Prefix = "v1:";

    public static InboxCursor After(RequestRow last)
    {
        ArgumentNullException.ThrowIfNull(last);
        return new InboxCursor(last.RequestedAt, last.Id);
    }

    /// <summary>"v1:{microseconds since the Unix epoch}:{id}" in base64url. timestamptz keeps microseconds, so this is exact.</summary>
    public string ToToken()
    {
        var micros = (RequestedAt.UtcTicks - DateTimeOffset.UnixEpoch.UtcTicks) / 10;
        var text = Prefix + micros.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + Id.ToString("N");
        return Convert.ToBase64String(System.Text.Encoding.ASCII.GetBytes(text)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    /// <summary>Null for the first page; a token this API did not issue is refused (workflow.cursor_invalid), never guessed at.</summary>
    public static InboxCursor? Parse(string? token)
    {
        if (string.IsNullOrEmpty(token))
        {
            return null;
        }

        var parts = Decode(token)?.Split(':');
        if (parts is not ["v1", var micros, var id]
            || !long.TryParse(micros, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var m)
            || m > (DateTimeOffset.MaxValue.UtcTicks - DateTimeOffset.UnixEpoch.UtcTicks) / 10
            || !Guid.TryParseExact(id, "N", out var g))
        {
            throw new DomainException("workflow.cursor_invalid", "رابط الصفحة التالية من صندوق الطلبات غير صالح. افتح الصندوق من أوله ثم انتقل بين صفحاته.");
        }

        return new InboxCursor(new DateTimeOffset(DateTimeOffset.UnixEpoch.UtcTicks + (m * 10), TimeSpan.Zero), g);
    }

    private static string? Decode(string token)
    {
        if (token.Length > 96 || token.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '-' or '_')))
        {
            return null;
        }

        var base64 = token.Replace('-', '+').Replace('_', '/');
        var padded = base64.PadRight(base64.Length + ((4 - (base64.Length % 4)) % 4), '=');
        var bytes = new byte[padded.Length];
        return Convert.TryFromBase64String(padded, bytes, out var n) ? System.Text.Encoding.ASCII.GetString(bytes, 0, n) : null;
    }
}

/// <summary>A return or a response in a request's conversation.</summary>
public sealed record NoteRow(int Seq, int StepNo, string Kind, Guid Actor, DateTimeOffset At, string Text);

public sealed record GeneralRequestRow(Guid Id, Guid UnitId, string Subject, string Details, Money Amount, Guid CreatedBy, DateTimeOffset CreatedAt);

public interface IWorkflowStore
{
    Task<string?> DocumentTypeNameAsync(IUnitOfWork unit, string code, CancellationToken cancellationToken);

    Task<IReadOnlyList<(string Code, string Name)>> DocumentTypesAsync(IUnitOfWork unit, CancellationToken cancellationToken);

    /// <summary>Serialises changes to one document type's routes ("lock|tenant|workflow.routes|type").</summary>
    Task LockRoutesAsync(IUnitOfWork unit, string documentType, CancellationToken cancellationToken);

    Task<RouteRow?> RouteAsync(IUnitOfWork unit, Guid routeId, CancellationToken cancellationToken);

    Task<RouteRow?> RouteAtAsync(IUnitOfWork unit, string documentType, Guid scopeUnitId, CancellationToken cancellationToken);

    Task<IReadOnlyList<RouteRow>> RoutesAsync(IUnitOfWork unit, CancellationToken cancellationToken);

    /// <summary>Every version of the route, oldest first, with its steps.</summary>
    Task<IReadOnlyList<RouteVersionRow>> VersionsAsync(IUnitOfWork unit, Guid routeId, CancellationToken cancellationToken);

    Task InsertRouteAsync(IUnitOfWork unit, RouteRow route, CancellationToken cancellationToken);

    Task InsertVersionAsync(IUnitOfWork unit, RouteVersionRow version, CancellationToken cancellationToken);

    Task<AppliedRoute?> ApplicableRouteAsync(IUnitOfWork unit, string documentType, Guid unitId, DateTimeOffset now, CancellationToken cancellationToken);

    Task<bool> HasOpenRequestAsync(IUnitOfWork unit, string documentType, Guid documentId, CancellationToken cancellationToken);

    Task InsertRequestAsync(IUnitOfWork unit, RequestRow request, IReadOnlyList<PlannedStep> plan, CancellationToken cancellationToken);

    /// <summary>The request locked for a decision (FOR UPDATE), or null when the caller cannot see it.</summary>
    Task<RequestRow?> RequestForUpdateAsync(IUnitOfWork unit, Guid requestId, CancellationToken cancellationToken);

    Task<RequestRow?> RequestAsync(IUnitOfWork unit, Guid requestId, CancellationToken cancellationToken);

    Task<IReadOnlyList<PlannedStep>> PlanAsync(IUnitOfWork unit, Guid requestId, CancellationToken cancellationToken);

    Task UpdateStepAsync(IUnitOfWork unit, Guid requestId, int stepNo, StepStatus status, Guid? actedBy, DateTimeOffset? actedAt, string comment, Money? approvedAmount, CancellationToken cancellationToken);

    Task UpdateStepAsync(IUnitOfWork unit, Guid requestId, int stepNo, StepStatus status, Guid? actedBy, DateTimeOffset? actedAt, string comment, CancellationToken cancellationToken) =>
        UpdateStepAsync(unit, requestId, stepNo, status, actedBy, actedAt, comment, null, cancellationToken);

    Task CloseRequestAsync(IUnitOfWork unit, Guid requestId, string status, DateTimeOffset decidedAt, Money? approvedAmount, CancellationToken cancellationToken);

    Task CloseRequestAsync(IUnitOfWork unit, Guid requestId, string status, DateTimeOffset decidedAt, CancellationToken cancellationToken) =>
        CloseRequestAsync(unit, requestId, status, decidedAt, null, cancellationToken);

    /// <summary>Moves an open request between pending and returned.</summary>
    Task SetOpenStatusAsync(IUnitOfWork unit, Guid requestId, string status, CancellationToken cancellationToken);

    Task AddNoteAsync(IUnitOfWork unit, Guid requestId, int stepNo, string kind, Guid actor, DateTimeOffset at, string text, CancellationToken cancellationToken);

    Task<IReadOnlyList<NoteRow>> NotesAsync(IUnitOfWork unit, Guid requestId, CancellationToken cancellationToken);

    /// <summary>
    /// Open requests the caller can see (RLS) and may decide now, with their pending step, oldest first. The role and place test is in
    /// the query: the pending step's role must be one of <paramref name="grants"/>, held at the request's unit or above it.
    /// Ordered by (requested_at, id); <paramref name="after"/> starts strictly after that key.
    /// </summary>
    Task<IReadOnlyList<(RequestRow Request, PlannedStep Pending)>> OpenRequestsAsync(IUnitOfWork unit, Guid actor, IReadOnlyList<RoleGrant> grants, InboxCursor? after, int limit, CancellationToken cancellationToken);

    Task<IReadOnlyList<RequestRow>> RequestsByAsync(IUnitOfWork unit, Guid requestedBy, int limit, CancellationToken cancellationToken);

    Task InsertGeneralRequestAsync(IUnitOfWork unit, GeneralRequestRow request, CancellationToken cancellationToken);

    Task<GeneralRequestRow?> GeneralRequestAsync(IUnitOfWork unit, Guid id, CancellationToken cancellationToken);

    /// <summary>The open request of a document, locked, or null.</summary>
    Task<RequestRow?> OpenRequestForUpdateAsync(IUnitOfWork unit, string documentType, Guid documentId, CancellationToken cancellationToken);

    /// <summary>The latest request of a document, whatever its status.</summary>
    Task<RequestRow?> LatestRequestAsync(IUnitOfWork unit, string documentType, Guid documentId, CancellationToken cancellationToken);

    Task<bool> HasOpenExceptionAsync(IUnitOfWork unit, string kind, Guid subjectId, int? stepNo, CancellationToken cancellationToken);

    Task InsertExceptionAsync(IUnitOfWork unit, ExceptionRow item, CancellationToken cancellationToken);

    /// <summary>Open items, oldest due first; of one owner when given.</summary>
    Task<IReadOnlyList<ExceptionRow>> OpenExceptionsAsync(IUnitOfWork unit, Guid? owner, CancellationToken cancellationToken);

    Task<IReadOnlyList<ExceptionRow>> OpenExceptionsForAsync(IUnitOfWork unit, Guid subjectId, CancellationToken cancellationToken);

    Task<ExceptionRow?> ExceptionAsync(IUnitOfWork unit, Guid id, CancellationToken cancellationToken);

    Task ResolveExceptionAsync(IUnitOfWork unit, Guid id, DateTimeOffset at, string by, string resolution, CancellationToken cancellationToken);

    /// <summary>Whether the unit exists and is open (Organization's published read model, TD-036).</summary>
    Task<bool> ActiveUnitAsync(IUnitOfWork unit, Guid unitId, CancellationToken cancellationToken);
}
