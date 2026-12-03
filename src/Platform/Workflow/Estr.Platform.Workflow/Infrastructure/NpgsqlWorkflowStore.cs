using Estr.Contracts.Abstractions;
using Estr.Kernel;
using Estr.Persistence;
using Estr.Platform.Access.Contracts;
using Estr.Platform.Workflow.Application;
using Estr.Platform.Workflow.Domain;
using Npgsql;
using NpgsqlTypes;

namespace Estr.Platform.Workflow.Infrastructure;

/// <summary>Workflow tables in the tenant schema. Every query also filters on tenant_id; RLS is the second wall.</summary>
public sealed class NpgsqlWorkflowStore : IWorkflowStore
{
    private const string RouteColumns = "r.id, r.document_type, r.scope_unit_id, r.name, r.created_at, r.created_by, r.owner_user_id, (SELECT o.name FROM org_units o WHERE o.tenant_id = r.tenant_id AND o.id = r.scope_unit_id)";

    private const string RequestColumns =
        "q.id, q.document_type, q.document_id, q.document_ref, q.unit_id, q.amount, q.currency, q.requested_by, q.requested_at, q.route_id, q.route_version, q.status, q.decided_at, q.approved_amount";

    private const string StepColumns = "s.step_no, s.name, s.role_code, s.min_amount, s.max_amount, s.currency, s.status, s.acted_by, s.acted_at, s.comment, s.approved_amount";

    public async Task<string?> DocumentTypeNameAsync(IUnitOfWork unit, string code, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command("SELECT name FROM workflow_document_types WHERE tenant_id = @t AND code = @c");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("c", code);
        return await cmd.ExecuteScalarAsync(cancellationToken) as string;
    }

    public async Task<IReadOnlyList<(string Code, string Name)>> DocumentTypesAsync(IUnitOfWork unit, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command("SELECT code, name FROM workflow_document_types WHERE tenant_id = @t ORDER BY code");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        var list = new List<(string, string)>();
        while (await r.ReadAsync(cancellationToken))
        {
            list.Add((r.GetString(0), r.GetString(1)));
        }

        return list;
    }

    public async Task LockRoutesAsync(IUnitOfWork unit, string documentType, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command("SELECT pg_advisory_xact_lock(hashtextextended(@k, 0))");
        cmd.Parameters.AddWithValue("k", "lock|" + s.Tenant.Id + "|workflow.routes|" + documentType);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<RouteRow?> RouteAsync(IUnitOfWork unit, Guid routeId, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command($"SELECT {RouteColumns} FROM approval_routes r WHERE r.tenant_id = @t AND r.id = @id");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("id", routeId);
        return await SingleRouteAsync(cmd, cancellationToken);
    }

    public async Task<RouteRow?> RouteAtAsync(IUnitOfWork unit, string documentType, Guid scopeUnitId, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command($"SELECT {RouteColumns} FROM approval_routes r WHERE r.tenant_id = @t AND r.document_type = @d AND r.scope_unit_id = @u");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("d", documentType);
        cmd.Parameters.AddWithValue("u", scopeUnitId);
        return await SingleRouteAsync(cmd, cancellationToken);
    }

    public async Task<IReadOnlyList<RouteRow>> RoutesAsync(IUnitOfWork unit, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command($"SELECT {RouteColumns} FROM approval_routes r WHERE r.tenant_id = @t ORDER BY r.document_type, r.name");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        var list = new List<RouteRow>();
        while (await r.ReadAsync(cancellationToken))
        {
            list.Add(ReadRoute(r));
        }

        return list;
    }

    public async Task<IReadOnlyList<RouteVersionRow>> VersionsAsync(IUnitOfWork unit, Guid routeId, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        var versions = new List<(int Version, DateTimeOffset From, string Note, DateTimeOffset At, string By)>();
        await using (var cmd = s.Command("SELECT version, effective_from, note, created_at, created_by FROM approval_route_versions WHERE tenant_id = @t AND route_id = @r ORDER BY version"))
        {
            cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
            cmd.Parameters.AddWithValue("r", routeId);
            await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
            while (await r.ReadAsync(cancellationToken))
            {
                versions.Add((r.GetInt32(0), Utc(r, 1), r.GetString(2), Utc(r, 3), r.GetString(4)));
            }
        }

        var steps = new Dictionary<int, List<RouteStep>>();
        await using (var cmd = s.Command("SELECT version, step_no, name, role_code, min_amount, max_amount, currency FROM approval_route_steps WHERE tenant_id = @t AND route_id = @r ORDER BY version, step_no"))
        {
            cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
            cmd.Parameters.AddWithValue("r", routeId);
            await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
            while (await r.ReadAsync(cancellationToken))
            {
                var v = r.GetInt32(0);
                if (!steps.TryGetValue(v, out var list))
                {
                    steps[v] = list = [];
                }

                var currency = Currency.Of(r.GetString(6));
                list.Add(new RouteStep(r.GetInt32(1), r.GetString(2), r.GetString(3), ReadMoney(r, 4, currency), ReadNullableMoney(r, 5, currency)));
            }
        }

        return versions.Select(v => new RouteVersionRow(routeId, v.Version, v.From, v.Note, v.At, v.By, steps.GetValueOrDefault(v.Version) ?? [])).ToList();
    }

    public async Task InsertRouteAsync(IUnitOfWork unit, RouteRow route, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command(
            "INSERT INTO approval_routes (tenant_id, id, document_type, scope_unit_id, name, created_at, created_by, owner_user_id) VALUES (@t, @id, @d, @u, @n, @at, @by, @owner)");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("id", route.Id);
        cmd.Parameters.AddWithValue("d", route.DocumentType);
        cmd.Parameters.AddWithValue("u", route.ScopeUnitId);
        cmd.Parameters.AddWithValue("n", route.Name);
        cmd.Parameters.AddWithValue("at", Z(route.CreatedAt));
        cmd.Parameters.AddWithValue("by", route.CreatedBy);
        cmd.Parameters.Add(new NpgsqlParameter("owner", NpgsqlDbType.Uuid) { Value = route.OwnerUserId is { } o ? o : DBNull.Value });
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task InsertVersionAsync(IUnitOfWork unit, RouteVersionRow version, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using (var cmd = s.Command(
            "INSERT INTO approval_route_versions (tenant_id, route_id, version, effective_from, note, created_at, created_by) VALUES (@t, @r, @v, @from, @note, @at, @by)"))
        {
            cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
            cmd.Parameters.AddWithValue("r", version.RouteId);
            cmd.Parameters.AddWithValue("v", version.Version);
            cmd.Parameters.AddWithValue("from", Z(version.EffectiveFrom));
            cmd.Parameters.AddWithValue("note", version.Note);
            cmd.Parameters.AddWithValue("at", Z(version.CreatedAt));
            cmd.Parameters.AddWithValue("by", version.CreatedBy);
            await cmd.ExecuteNonQueryAsync(cancellationToken);
        }

        foreach (var step in version.Steps)
        {
            await using var cmd = s.Command(
                "INSERT INTO approval_route_steps (tenant_id, route_id, version, step_no, name, role_code, min_amount, max_amount, currency) VALUES (@t, @r, @v, @no, @n, @role, @min, @max, @cur)");
            cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
            cmd.Parameters.AddWithValue("r", version.RouteId);
            cmd.Parameters.AddWithValue("v", version.Version);
            cmd.Parameters.AddWithValue("no", step.No);
            cmd.Parameters.AddWithValue("n", step.Name);
            cmd.Parameters.AddWithValue("role", step.RoleCode);
            cmd.Parameters.Add(AmountParameter("min", step.MinAmount));
            cmd.Parameters.Add(AmountParameter("max", step.MaxAmount));
            cmd.Parameters.AddWithValue("cur", step.MinAmount.Currency.Code);
            await cmd.ExecuteNonQueryAsync(cancellationToken);
        }
    }

    public async Task<AppliedRoute?> ApplicableRouteAsync(IUnitOfWork unit, string documentType, Guid unitId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        Guid routeId;
        string name;
        int version;
        Guid? owner;
        await using (var cmd = s.Command(
            """
            SELECT r.id, r.name, v.version, r.owner_user_id
            FROM approval_routes r
            JOIN org_unit_paths p ON p.tenant_id = r.tenant_id AND p.ancestor_id = r.scope_unit_id AND p.descendant_id = @unit
            JOIN LATERAL (
                SELECT version FROM approval_route_versions v
                WHERE v.tenant_id = r.tenant_id AND v.route_id = r.id AND v.effective_from <= @now
                ORDER BY v.version DESC LIMIT 1 -- estr-allow:order-unique version is unique within one route (primary key)
                ) v ON true
            WHERE r.tenant_id = @t AND r.document_type = @d
            ORDER BY p.depth -- estr-allow:order-unique one ancestor per depth on a tree path, and one route per scope unit and document type
            LIMIT 1
            """))
        {
            cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
            cmd.Parameters.AddWithValue("d", documentType);
            cmd.Parameters.AddWithValue("unit", unitId);
            cmd.Parameters.AddWithValue("now", Z(now));
            await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
            if (!await r.ReadAsync(cancellationToken))
            {
                return null;
            }

            (routeId, name, version, owner) = (r.GetGuid(0), r.GetString(1), r.GetInt32(2), r.IsDBNull(3) ? null : r.GetGuid(3));
        }

        var steps = (await VersionsAsync(unit, routeId, cancellationToken)).Single(v => v.Version == version).Steps;
        return new AppliedRoute(routeId, name, version, steps, owner);
    }

    public async Task<bool> HasOpenRequestAsync(IUnitOfWork unit, string documentType, Guid documentId, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command(
            "SELECT EXISTS (SELECT 1 FROM approval_requests WHERE tenant_id = @t AND document_type = @d AND document_id = @id AND status IN ('pending', 'returned'))");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("d", documentType);
        cmd.Parameters.AddWithValue("id", documentId);
        return await cmd.ExecuteScalarAsync(cancellationToken) is true;
    }

    public async Task InsertRequestAsync(IUnitOfWork unit, RequestRow request, IReadOnlyList<PlannedStep> plan, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using (var cmd = s.Command(
            """
            INSERT INTO approval_requests (tenant_id, id, document_type, document_id, document_ref, unit_id, amount, currency, requested_by, requested_at, route_id, route_version, status)
            VALUES (@t, @id, @d, @doc, @ref, @unit, @amount, @cur, @by, @at, @route, @version, 'pending')
            """))
        {
            cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
            cmd.Parameters.AddWithValue("id", request.Id);
            cmd.Parameters.AddWithValue("d", request.DocumentType);
            cmd.Parameters.AddWithValue("doc", request.DocumentId);
            cmd.Parameters.AddWithValue("ref", request.DocumentRef);
            cmd.Parameters.AddWithValue("unit", request.UnitId);
            cmd.Parameters.Add(AmountParameter("amount", request.Amount));
            cmd.Parameters.AddWithValue("cur", request.Amount.Currency.Code);
            cmd.Parameters.AddWithValue("by", request.RequestedBy);
            cmd.Parameters.AddWithValue("at", Z(request.RequestedAt));
            cmd.Parameters.AddWithValue("route", request.RouteId);
            cmd.Parameters.AddWithValue("version", request.RouteVersion);
            await cmd.ExecuteNonQueryAsync(cancellationToken);
        }

        foreach (var p in plan)
        {
            await using var cmd = s.Command(
                """
                INSERT INTO approval_request_steps (tenant_id, request_id, step_no, name, role_code, min_amount, max_amount, currency, status)
                VALUES (@t, @r, @no, @n, @role, @min, @max, @cur, @status)
                """);
            cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
            cmd.Parameters.AddWithValue("r", request.Id);
            cmd.Parameters.AddWithValue("no", p.Step.No);
            cmd.Parameters.AddWithValue("n", p.Step.Name);
            cmd.Parameters.AddWithValue("role", p.Step.RoleCode);
            cmd.Parameters.Add(AmountParameter("min", p.Step.MinAmount));
            cmd.Parameters.Add(AmountParameter("max", p.Step.MaxAmount));
            cmd.Parameters.AddWithValue("cur", p.Step.MinAmount.Currency.Code);
            cmd.Parameters.AddWithValue("status", ApprovalRules.StatusCode(p.Status));
            await cmd.ExecuteNonQueryAsync(cancellationToken);
        }
    }

    public Task<RequestRow?> RequestForUpdateAsync(IUnitOfWork unit, Guid requestId, CancellationToken cancellationToken) =>
        ReadRequestAsync(unit, requestId, " FOR UPDATE", cancellationToken);

    public Task<RequestRow?> RequestAsync(IUnitOfWork unit, Guid requestId, CancellationToken cancellationToken) =>
        ReadRequestAsync(unit, requestId, string.Empty, cancellationToken);

    public async Task<IReadOnlyList<PlannedStep>> PlanAsync(IUnitOfWork unit, Guid requestId, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command($"SELECT {StepColumns} FROM approval_request_steps s WHERE s.tenant_id = @t AND s.request_id = @r ORDER BY s.step_no");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("r", requestId);
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        var list = new List<PlannedStep>();
        while (await r.ReadAsync(cancellationToken))
        {
            list.Add(ReadStep(r, 0));
        }

        return list;
    }

    public async Task UpdateStepAsync(IUnitOfWork unit, Guid requestId, int stepNo, StepStatus status, Guid? actedBy, DateTimeOffset? actedAt, string comment, Money? approvedAmount, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command(
            "UPDATE approval_request_steps SET status = @status, acted_by = @by, acted_at = @at, comment = @comment, approved_amount = @approved WHERE tenant_id = @t AND request_id = @r AND step_no = @no AND (@cur::text IS NULL OR currency = @cur::text)");
        cmd.Parameters.Add(new NpgsqlParameter("cur", NpgsqlDbType.Text) { Value = approvedAmount is null ? DBNull.Value : approvedAmount.Currency.Code });
        cmd.Parameters.Add(AmountParameter("approved", approvedAmount));
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("r", requestId);
        cmd.Parameters.AddWithValue("no", stepNo);
        cmd.Parameters.AddWithValue("status", ApprovalRules.StatusCode(status));
        cmd.Parameters.Add(new NpgsqlParameter("by", NpgsqlDbType.Uuid) { Value = actedBy is { } b ? b : DBNull.Value });
        cmd.Parameters.Add(new NpgsqlParameter("at", NpgsqlDbType.TimestampTz) { Value = actedAt is { } a ? Z(a) : DBNull.Value });
        cmd.Parameters.AddWithValue("comment", comment);
        await EnsureWrittenAsync(s, await cmd.ExecuteNonQueryAsync(cancellationToken), StepCurrencySql, requestId, stepNo, approvedAmount, cancellationToken);
    }

    public async Task CloseRequestAsync(IUnitOfWork unit, Guid requestId, string status, DateTimeOffset decidedAt, Money? approvedAmount, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command("UPDATE approval_requests SET status = @status, decided_at = @at, approved_amount = @approved WHERE tenant_id = @t AND id = @id AND (@cur::text IS NULL OR currency = @cur::text)");
        cmd.Parameters.Add(new NpgsqlParameter("cur", NpgsqlDbType.Text) { Value = approvedAmount is null ? DBNull.Value : approvedAmount.Currency.Code });
        cmd.Parameters.Add(AmountParameter("approved", approvedAmount));
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("id", requestId);
        cmd.Parameters.AddWithValue("status", status);
        cmd.Parameters.AddWithValue("at", Z(decidedAt));
        await EnsureWrittenAsync(s, await cmd.ExecuteNonQueryAsync(cancellationToken), RequestCurrencySql, requestId, null, approvedAmount, cancellationToken);
    }

    public async Task SetOpenStatusAsync(IUnitOfWork unit, Guid requestId, string status, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command("UPDATE approval_requests SET status = @status WHERE tenant_id = @t AND id = @id");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("id", requestId);
        cmd.Parameters.AddWithValue("status", status);
        await EnsureWrittenAsync(s, await cmd.ExecuteNonQueryAsync(cancellationToken), RequestCurrencySql, requestId, null, null, cancellationToken);
    }

    public async Task AddNoteAsync(IUnitOfWork unit, Guid requestId, int stepNo, string kind, Guid actor, DateTimeOffset at, string text, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command(
            """
            INSERT INTO approval_request_notes (tenant_id, request_id, seq, step_no, kind, actor, at, text)
            VALUES (@t, @r, (SELECT coalesce(max(seq), 0) + 1 FROM approval_request_notes WHERE tenant_id = @t AND request_id = @r), @no, @k, @a, @at, @text)
            """);
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("r", requestId);
        cmd.Parameters.AddWithValue("no", stepNo);
        cmd.Parameters.AddWithValue("k", kind);
        cmd.Parameters.AddWithValue("a", actor);
        cmd.Parameters.AddWithValue("at", Z(at));
        cmd.Parameters.AddWithValue("text", text);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<NoteRow>> NotesAsync(IUnitOfWork unit, Guid requestId, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command("SELECT seq, step_no, kind, actor, at, text FROM approval_request_notes WHERE tenant_id = @t AND request_id = @r ORDER BY seq");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("r", requestId);
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        var list = new List<NoteRow>();
        while (await r.ReadAsync(cancellationToken))
        {
            list.Add(new NoteRow(r.GetInt32(0), r.GetInt32(1), r.GetString(2), r.GetGuid(3), Utc(r, 4), r.GetString(5)));
        }

        return list;
    }

    public async Task<IReadOnlyList<(RequestRow Request, PlannedStep Pending)>> OpenRequestsAsync(IUnitOfWork unit, Guid actor, IReadOnlyList<RoleGrant> grants, InboxCursor? after, int limit, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command(
            $"""
            SELECT {RequestColumns}, {StepColumns}
            FROM approval_requests q
            JOIN approval_request_steps s ON s.tenant_id = q.tenant_id AND s.request_id = q.id AND s.status = 'pending'
            WHERE q.tenant_id = @t AND q.status = 'pending'
              AND q.requested_by <> @actor
              AND NOT EXISTS (SELECT 1 FROM approval_request_steps previous WHERE previous.tenant_id = q.tenant_id
                              AND previous.request_id = q.id AND previous.status = 'approved' AND previous.acted_by = @actor)
              AND EXISTS (SELECT 1 FROM unnest(@grant_roles::text[], @grant_units::uuid[]) AS g(role_code, unit_id)
                          JOIN org_unit_paths p ON p.tenant_id = q.tenant_id AND p.ancestor_id = g.unit_id AND p.descendant_id = q.unit_id
                          WHERE g.role_code = s.role_code)
              AND (@first OR (q.requested_at, q.id) > (@after_time, @after_id))
            ORDER BY q.requested_at, q.id
            LIMIT @limit
            """);
        cmd.Parameters.Add(new NpgsqlParameter("grant_roles", NpgsqlDbType.Array | NpgsqlDbType.Text) { Value = grants.Select(g => g.RoleCode).ToArray() });
        cmd.Parameters.Add(new NpgsqlParameter("grant_units", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = grants.Select(g => g.UnitId).ToArray() });
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("actor", actor);
        cmd.Parameters.AddWithValue("first", after is null);
        cmd.Parameters.AddWithValue("after_time", Z(after?.RequestedAt ?? DateTimeOffset.UnixEpoch));
        cmd.Parameters.AddWithValue("after_id", after?.Id ?? Guid.Empty);
        cmd.Parameters.AddWithValue("limit", limit);
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        var list = new List<(RequestRow, PlannedStep)>();
        while (await r.ReadAsync(cancellationToken))
        {
            list.Add((ReadRequest(r), ReadStep(r, 14)));
        }

        return list;
    }

    public async Task<IReadOnlyList<RequestRow>> RequestsByAsync(IUnitOfWork unit, Guid requestedBy, int limit, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command($"SELECT {RequestColumns} FROM approval_requests q WHERE q.tenant_id = @t AND q.requested_by = @u ORDER BY q.requested_at DESC, q.id DESC LIMIT @limit");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("u", requestedBy);
        cmd.Parameters.AddWithValue("limit", limit);
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        var list = new List<RequestRow>();
        while (await r.ReadAsync(cancellationToken))
        {
            list.Add(ReadRequest(r));
        }

        return list;
    }

    public async Task InsertGeneralRequestAsync(IUnitOfWork unit, GeneralRequestRow request, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command(
            "INSERT INTO general_requests (tenant_id, id, unit_id, subject, details, amount, currency, created_by, created_at) VALUES (@t, @id, @unit, @subject, @details, @amount, @cur, @by, @at)");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("id", request.Id);
        cmd.Parameters.AddWithValue("unit", request.UnitId);
        cmd.Parameters.AddWithValue("subject", request.Subject);
        cmd.Parameters.AddWithValue("details", request.Details);
        cmd.Parameters.Add(AmountParameter("amount", request.Amount));
        cmd.Parameters.AddWithValue("cur", request.Amount.Currency.Code);
        cmd.Parameters.AddWithValue("by", request.CreatedBy);
        cmd.Parameters.AddWithValue("at", Z(request.CreatedAt));
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<GeneralRequestRow?> GeneralRequestAsync(IUnitOfWork unit, Guid id, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command("SELECT id, unit_id, subject, details, amount, currency, created_by, created_at FROM general_requests WHERE tenant_id = @t AND id = @id");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("id", id);
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        return await r.ReadAsync(cancellationToken)
            ? new GeneralRequestRow(r.GetGuid(0), r.GetGuid(1), r.GetString(2), r.GetString(3), ReadMoney(r, 4, Currency.Of(r.GetString(5))), r.GetGuid(6), Utc(r, 7))
            : null;
    }

    public async Task<RequestRow?> OpenRequestForUpdateAsync(IUnitOfWork unit, string documentType, Guid documentId, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command($"SELECT {RequestColumns} FROM approval_requests q WHERE q.tenant_id = @t AND q.document_type = @d AND q.document_id = @doc AND q.status IN ('pending', 'returned') FOR UPDATE");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("d", documentType);
        cmd.Parameters.AddWithValue("doc", documentId);
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        return await r.ReadAsync(cancellationToken) ? ReadRequest(r) : null;
    }

    public async Task<RequestRow?> LatestRequestAsync(IUnitOfWork unit, string documentType, Guid documentId, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command($"SELECT {RequestColumns} FROM approval_requests q WHERE q.tenant_id = @t AND q.document_type = @d AND q.document_id = @doc ORDER BY q.requested_at DESC, q.id DESC LIMIT 1");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("d", documentType);
        cmd.Parameters.AddWithValue("doc", documentId);
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        return await r.ReadAsync(cancellationToken) ? ReadRequest(r) : null;
    }

    private const string ExceptionColumns =
        "id, kind, subject_type, subject_id, step_no, title, detail, owner_user_id, due_at, status, raised_at, resolved_at, resolved_by, resolution";

    public async Task<bool> HasOpenExceptionAsync(IUnitOfWork unit, string kind, Guid subjectId, int? stepNo, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command(
            "SELECT EXISTS (SELECT 1 FROM exception_items WHERE tenant_id = @t AND kind = @k AND subject_id = @s AND coalesce(step_no, 0) = coalesce(@n, 0) AND status = 'open')");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("k", kind);
        cmd.Parameters.AddWithValue("s", subjectId);
        cmd.Parameters.Add(new NpgsqlParameter("n", NpgsqlDbType.Integer) { Value = stepNo is { } n ? n : DBNull.Value });
        return await cmd.ExecuteScalarAsync(cancellationToken) is true;
    }

    public async Task InsertExceptionAsync(IUnitOfWork unit, ExceptionRow item, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command(
            """
            INSERT INTO exception_items (tenant_id, id, kind, subject_type, subject_id, step_no, title, detail, owner_user_id, due_at, status, raised_at)
            VALUES (@t, @id, @k, @st, @s, @n, @title, @detail, @owner, @due, 'open', @at)
            """);
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("id", item.Id);
        cmd.Parameters.AddWithValue("k", item.Kind);
        cmd.Parameters.AddWithValue("st", item.SubjectType);
        cmd.Parameters.AddWithValue("s", item.SubjectId);
        cmd.Parameters.Add(new NpgsqlParameter("n", NpgsqlDbType.Integer) { Value = item.StepNo is { } n ? n : DBNull.Value });
        cmd.Parameters.AddWithValue("title", item.Title);
        cmd.Parameters.AddWithValue("detail", item.Detail);
        cmd.Parameters.Add(new NpgsqlParameter("owner", NpgsqlDbType.Uuid) { Value = item.OwnerUserId is { } o ? o : DBNull.Value });
        cmd.Parameters.AddWithValue("due", Z(item.DueAt));
        cmd.Parameters.AddWithValue("at", Z(item.RaisedAt));
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ExceptionRow>> OpenExceptionsAsync(IUnitOfWork unit, Guid? owner, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command($"SELECT {ExceptionColumns} FROM exception_items WHERE tenant_id = @t AND status = 'open' AND (@o::uuid IS NULL OR owner_user_id = @o::uuid) ORDER BY due_at, id LIMIT 500");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.Add(new NpgsqlParameter("o", NpgsqlDbType.Uuid) { Value = owner is { } o ? o : DBNull.Value });
        return await ExceptionsAsync(cmd, cancellationToken);
    }

    public async Task<IReadOnlyList<ExceptionRow>> OpenExceptionsForAsync(IUnitOfWork unit, Guid subjectId, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command($"SELECT {ExceptionColumns} FROM exception_items WHERE tenant_id = @t AND status = 'open' AND subject_id = @s ORDER BY due_at");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("s", subjectId);
        return await ExceptionsAsync(cmd, cancellationToken);
    }

    public async Task<ExceptionRow?> ExceptionAsync(IUnitOfWork unit, Guid id, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command($"SELECT {ExceptionColumns} FROM exception_items WHERE tenant_id = @t AND id = @id");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("id", id);
        var rows = await ExceptionsAsync(cmd, cancellationToken);
        return rows.Count > 0 ? rows[0] : null;
    }

    public async Task ResolveExceptionAsync(IUnitOfWork unit, Guid id, DateTimeOffset at, string by, string resolution, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command("UPDATE exception_items SET status = 'resolved', resolved_at = @at, resolved_by = @by, resolution = @r WHERE tenant_id = @t AND id = @id AND status = 'open'");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("id", id);
        cmd.Parameters.AddWithValue("at", Z(at));
        cmd.Parameters.AddWithValue("by", by);
        cmd.Parameters.AddWithValue("r", resolution);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task<IReadOnlyList<ExceptionRow>> ExceptionsAsync(NpgsqlCommand cmd, CancellationToken cancellationToken)
    {
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        var list = new List<ExceptionRow>();
        while (await r.ReadAsync(cancellationToken))
        {
            list.Add(new ExceptionRow(r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetGuid(3), r.IsDBNull(4) ? null : r.GetInt32(4), r.GetString(5), r.GetString(6),
                r.IsDBNull(7) ? null : r.GetGuid(7), Utc(r, 8), r.GetString(9), Utc(r, 10), r.IsDBNull(11) ? null : Utc(r, 11),
                r.IsDBNull(12) ? null : r.GetString(12), r.IsDBNull(13) ? null : r.GetString(13)));
        }

        return list;
    }

    public async Task<bool> ActiveUnitAsync(IUnitOfWork unit, Guid unitId, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command("SELECT EXISTS (SELECT 1 FROM org_units WHERE tenant_id = @t AND id = @id AND closed_at IS NULL)");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("id", unitId);
        return await cmd.ExecuteScalarAsync(cancellationToken) is true;
    }

    private static async Task<RequestRow?> ReadRequestAsync(IUnitOfWork unit, Guid requestId, string suffix, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command($"SELECT {RequestColumns} FROM approval_requests q WHERE q.tenant_id = @t AND q.id = @id{suffix}");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("id", requestId);
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        return await r.ReadAsync(cancellationToken) ? ReadRequest(r) : null;
    }

    private static async Task<RouteRow?> SingleRouteAsync(NpgsqlCommand cmd, CancellationToken cancellationToken)
    {
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        return await r.ReadAsync(cancellationToken) ? ReadRoute(r) : null;
    }

    private static RouteRow ReadRoute(NpgsqlDataReader r) =>
        new(r.GetGuid(0), r.GetString(1), r.GetGuid(2), r.GetString(3), Utc(r, 4), r.GetString(5), r.IsDBNull(6) ? null : r.GetGuid(6), r.IsDBNull(7) ? string.Empty : r.GetString(7));

    private static RequestRow ReadRequest(NpgsqlDataReader r) => new(
        r.GetGuid(0), r.GetString(1), r.GetGuid(2), r.GetString(3), r.GetGuid(4), ReadMoney(r, 5, Currency.Of(r.GetString(6))), r.GetGuid(7), Utc(r, 8),
        r.GetGuid(9), r.GetInt32(10), r.GetString(11), r.IsDBNull(12) ? null : Utc(r, 12), ReadNullableMoney(r, 13, Currency.Of(r.GetString(6))));

    private static PlannedStep ReadStep(NpgsqlDataReader r, int o)
    {
        var currency = Currency.Of(r.GetString(o + 5));
        return new(
            new RouteStep(r.GetInt32(o), r.GetString(o + 1), r.GetString(o + 2), ReadMoney(r, o + 3, currency), ReadNullableMoney(r, o + 4, currency)),
            ApprovalRules.ParseStatus(r.GetString(o + 6)),
            r.IsDBNull(o + 7) ? null : r.GetGuid(o + 7),
            r.IsDBNull(o + 8) ? null : Utc(r, o + 8),
            r.GetString(o + 9),
            ReadNullableMoney(r, o + 10, currency));
    }

    private static Money ReadMoney(NpgsqlDataReader r, int ordinal, Currency currency) => Money.Of(r.GetDecimal(ordinal), currency);

    private static Money? ReadNullableMoney(NpgsqlDataReader r, int ordinal, Currency currency) => r.IsDBNull(ordinal) ? null : ReadMoney(r, ordinal, currency);

    private const string StepCurrencySql = "SELECT currency FROM approval_request_steps WHERE tenant_id = @t AND request_id = @r AND step_no = @no";

    private const string RequestCurrencySql = "SELECT currency FROM approval_requests WHERE tenant_id = @t AND id = @r";

    /// <summary>
    /// The amount as the column holds it (money_amount, 0013): at most the decimals of its currency, never rounded here. An amount
    /// with more decimals than its currency is refused before the database sees it (the CHECK of 0013 is the wall behind this).
    /// </summary>
    private static NpgsqlParameter AmountParameter(string name, Money? value) =>
        value is null || value.IsAtCurrencyPrecision
            ? new(name, NpgsqlDbType.Numeric) { Value = value is null ? DBNull.Value : value.Amount }
            : throw new DomainException("money.not_rounded", $"المبلغ {value} فيه خانات أكثر من عملته {value.Currency.Code}، فلا يُحفظ. قرّبه بسياسة التقريب ثم أعد المحاولة.");

    /// <summary>
    /// An update of a request or a step writes exactly one row. When it does not, the reason is told apart, never guessed:
    /// the row is missing (an engine fault: the caller read it under lock, so this is not a user's mistake), or an approved
    /// amount was in another currency than the row (refused, not overwritten). An update that approves nothing (no amount)
    /// has no currency filter, so for it zero rows can only mean the row is missing.
    /// </summary>
    private static async Task EnsureWrittenAsync(INpgsqlTransactionScope s, int rows, string currencySql, Guid requestId, int? stepNo, Money? approvedAmount, CancellationToken cancellationToken)
    {
        if (rows == 1)
        {
            return;
        }

        var what = stepNo is { } no ? $"approval step {requestId}/{no}" : $"approval request {requestId}";
        var currency = await RowCurrencyAsync(s, currencySql, requestId, stepNo, cancellationToken)
            ?? throw new InvalidOperationException($"{what} does not exist in tenant {s.Tenant.Id}; nothing was written.");
        if (approvedAmount is not null && !string.Equals(currency, approvedAmount.Currency.Code, StringComparison.Ordinal))
        {
            throw new DomainException("money.currency_mismatch", $"المبلغ المعتمد بعملة {approvedAmount.Currency.Code} والطلب بعملة {currency}. لا يُحفظ مبلغ بعملة غير عملة الطلب؛ أعد إدخاله بعملة الطلب.");
        }

        throw new InvalidOperationException($"{what} exists in {currency}, yet the update wrote {rows} rows.");
    }

    private static async Task<string?> RowCurrencyAsync(INpgsqlTransactionScope s, string sql, Guid requestId, int? stepNo, CancellationToken cancellationToken)
    {
        await using var cmd = s.Command(sql);
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("r", requestId);
        if (stepNo is { } no)
        {
            cmd.Parameters.AddWithValue("no", no);
        }

        return await cmd.ExecuteScalarAsync(cancellationToken) is string c ? c.Trim() : null;
    }

    /// <summary>Npgsql writes a timestamptz only from an offset-0 value, and every instant is stored as UTC: normalise at the edge, whatever offset the caller sent.</summary>
    private static DateTimeOffset Z(DateTimeOffset value) => value.ToUniversalTime();

    /// <summary>timestamptz comes back as an offset-0 DateTimeOffset, the same instant that was written.</summary>
    private static DateTimeOffset Utc(NpgsqlDataReader r, int ordinal) => r.GetFieldValue<DateTimeOffset>(ordinal);

    private static INpgsqlTransactionScope Scope(IUnitOfWork unit) => (INpgsqlTransactionScope)unit;
}
