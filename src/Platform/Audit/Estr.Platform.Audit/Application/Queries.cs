using Estr.Contracts.Abstractions;
using System.Text.Json;
using Estr.Application;
using Estr.Kernel;
using Estr.Platform.Audit.Contracts;
using Estr.Platform.Identity.Contracts;

namespace Estr.Platform.Audit.Application;

/// <summary>Where a line was done from, when it carries a session.</summary>
public sealed record DeviceView(Guid SessionId, string? Kind, string? Ip, string? Agent, DateTime SignedInAt);

public sealed record AuditLineView(
    long Seq, DateTime At, string Actor, string? ActorName, string? OnBehalfOf, string Action, string ActionName, string Entity, string EntityId,
    JsonElement Data, DeviceView? Device);

public sealed record LinesView(IReadOnlyList<AuditLineView> Lines, long? NextBeforeSeq);

/// <summary>
/// "What was done in your name" (target-architecture §11): counts over the whole period, your sign-ins listed apart, and
/// the newest lines (done by you, for you, or tried on your name). The counts and sign-ins cannot be pushed out of view by
/// a flood of failed tries (review finding 7).
/// </summary>
public sealed record MineView(int Days, int SignIns, int FailedSignIns, int Lockouts, int Changes, IReadOnlyList<AuditLineView> SignInLines, IReadOnlyList<AuditLineView> Lines);

public sealed class AuditQueries(IUnitOfWorkFactory units, IAuditStore store, IAccessGuard access, IUserDirectory users, TimeProvider clock)
{
    public const int MaxLimit = 200;
    public const int MaxDays = 90;

    /// <summary>The tenant's log, newest first. Needs «audit.log.view» over the whole company.</summary>
    public async Task<LinesView> LinesAsync(ICommandContext context, LineFilter filter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        if (filter.Limit is < 1 or > MaxLimit)
        {
            throw new DomainException("audit.limit_invalid", $"عدد الأسطر في الصفحة من 1 إلى {MaxLimit}.");
        }

        if (filter.From is { } from && filter.To is { } to && to < from)
        {
            throw new DomainException("audit.range_invalid", "نهاية المدة قبل بدايتها. صحّح التاريخين.");
        }

        await using var unit = await units.BeginSnapshotAsync(context, cancellationToken);
        await access.DemandCompanyAsync(unit, context, AuditPermissions.LogView, cancellationToken);
        var lines = await store.LinesAsync(unit, filter, cancellationToken);
        var views = await ViewsAsync(unit, lines, cancellationToken);
        return new LinesView(views, lines.Count == filter.Limit ? lines[^1].Seq : null);
    }

    /// <summary>Any signed-in user, about themselves only.</summary>
    public async Task<MineView> MineAsync(ICommandContext context, int days, CancellationToken cancellationToken)
    {
        if (days is < 1 or > MaxDays)
        {
            throw new DomainException("audit.days_invalid", $"المدة من يوم إلى {MaxDays} يومًا.");
        }

        var userId = Actors.UserId(context.Actor) ?? throw new AccessDeniedException("access.denied", "سجّل الدخول لترى ما فُعل باسمك.");
        await using var unit = await units.BeginSnapshotAsync(context, cancellationToken);
        var me = await users.FindByIdAsync(unit, userId, cancellationToken)
            ?? throw new AccessDeniedException("access.denied", "حسابك غير موجود في هذه المنشأة.");
        var since = clock.GetUtcNow().UtcDateTime.AddDays(-days);
        var counts = await store.ActivityCountsAsync(unit, context.Actor, me.UsernameKey, since, cancellationToken);
        var signIns = await ViewsAsync(unit, await store.SignInsAsync(unit, context.Actor, since, 50, cancellationToken), cancellationToken);
        var lines = await ViewsAsync(unit, await store.AboutUserAsync(unit, context.Actor, me.UsernameKey, since, 200, cancellationToken), cancellationToken);
        return new MineView(days, counts.SignIns, counts.FailedSignIns, counts.Lockouts, counts.Changes, signIns, lines);
    }

    private async Task<IReadOnlyList<AuditLineView>> ViewsAsync(IUnitOfWork unit, IReadOnlyList<StoredLine> lines, CancellationToken cancellationToken)
    {
        var sessions = lines.Where(l => l.SessionId is not null).Select(l => l.SessionId!.Value).Distinct().ToList();
        var origins = (await store.SessionOriginsAsync(unit, sessions, cancellationToken)).ToDictionary(o => o.SessionId);
        var names = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var actor in lines.Select(l => l.Actor).Distinct(StringComparer.Ordinal))
        {
            names[actor] = Actors.UserId(actor) is { } id ? (await users.FindByIdAsync(unit, id, cancellationToken))?.DisplayName : null;
        }

        return lines.Select(l =>
        {
            using var doc = JsonDocument.Parse(l.Data);
            var device = l.SessionId is { } sid && origins.TryGetValue(sid, out var o) ? new DeviceView(sid, o.Kind, o.Ip, o.Agent, o.SignedInAt) : null;
            return new AuditLineView(l.Seq, l.At, l.Actor, names[l.Actor], l.OnBehalfOf, l.Action, ActionNames.Of(l.Action), l.Entity, l.EntityId, doc.RootElement.Clone(), device);
        }).ToList();
    }
}
