using Estr.Application;
using Estr.Kernel;
using Estr.Ping.Application;
using Estr.Ping.Contracts;
using Estr.Ping.Domain;
using Estr.TestHarness;

namespace Estr.Ping.Tests;

/// <summary>
/// Unit tests of the walking-skeleton command with in-memory fakes.
/// They prove ordering and atomicity in the handler; the same tests against real PostgreSQL are slice 0.2 (blocked, TD-001).
/// </summary>
public sealed class CreatePingHandlerTests
{
    private static CommandContext Ctx(string key, string actor = "u1", string onBehalfOf = "u1")
        => new("tenant-a", actor, onBehalfOf, new IdempotencyKey(key));

    [Test]
    public async Task Creates_entry_with_audit_and_outbox_in_one_commit()
    {
        var db = new FakeDatabase();
        var handler = db.Handler();

        var result = await handler.HandleAsync(Ctx("k-1"), new CreatePingRequest("  مرحبا  "), CancellationToken.None);

        Check.Equal("مرحبا", result.Message, "message is trimmed");
        Check.Equal(1, db.Commits, "one commit");
        Check.Equal(1, db.Entries.Count, "one entry");
        Check.Equal(1, db.Audit.Count, "one audit line");
        Check.Equal(1, db.Outbox.Count, "one outbox message");
        Check.Equal("ping.created", db.Outbox[0].Type, "event type");
        Check.Equal(1, db.Outbox[0].SchemaVersion, "schema version");
        Check.Equal("k-1", db.Outbox[0].IdempotencyKey, "outbox carries the idempotency key, not a business number");
    }

    [Test]
    public async Task Audit_records_real_actor_and_on_behalf_of()
    {
        var db = new FakeDatabase();
        await db.Handler().HandleAsync(Ctx("k-2", actor: "deputy", onBehalfOf: "manager"), new CreatePingRequest("x"), CancellationToken.None);
        Check.Equal("deputy", db.Audit[0].Actor, "real actor");
        Check.Equal("manager", db.Audit[0].OnBehalfOf, "on behalf of");
        Check.Equal("manager", db.Entries[0].CreatedBy, "record owner is the principal");
    }

    [Test]
    public async Task Same_key_same_body_returns_first_result_without_second_effect()
    {
        var db = new FakeDatabase();
        var handler = db.Handler();
        var first = await handler.HandleAsync(Ctx("k-3"), new CreatePingRequest("a"), CancellationToken.None);
        var second = await handler.HandleAsync(Ctx("k-3"), new CreatePingRequest("a"), CancellationToken.None);
        Check.Equal(first.Id, second.Id, "same id");
        Check.Equal(1, db.Commits, "no second commit");
        Check.Equal(1, db.Outbox.Count, "no second event");
    }

    [Test]
    public async Task Same_key_different_body_is_a_conflict()
    {
        var db = new FakeDatabase();
        var handler = db.Handler();
        await handler.HandleAsync(Ctx("k-4"), new CreatePingRequest("a"), CancellationToken.None);
        await Check.ThrowsAsync<IdempotencyConflictException>(
            () => handler.HandleAsync(Ctx("k-4"), new CreatePingRequest("b"), CancellationToken.None), "reuse key with new body");
        Check.Equal(1, db.Commits, "nothing written by the conflicting call");
    }

    [Test]
    public async Task Empty_message_is_refused_and_nothing_is_written()
    {
        var db = new FakeDatabase();
        var ex = await Check.ThrowsAsync<KernelRuleException>(
            () => db.Handler().HandleAsync(Ctx("k-5"), new CreatePingRequest("   "), CancellationToken.None), "empty message");
        Check.Equal("ping.message_required", ex.Code, "error code");
        Check.Equal(0, db.Commits + db.Entries.Count + db.Outbox.Count + db.Audit.Count, "no effect");
    }

    [Test]
    public async Task Failed_commit_leaves_no_entry_audit_or_event()
    {
        var db = new FakeDatabase { FailCommit = true };
        await Check.ThrowsAsync<InvalidOperationException>(
            () => db.Handler().HandleAsync(Ctx("k-6"), new CreatePingRequest("a"), CancellationToken.None), "commit fails");
        Check.Equal(0, db.Entries.Count + db.Outbox.Count + db.Audit.Count, "all-or-nothing");
    }

    [Test]
    public async Task Replay_of_untrimmed_body_is_not_a_conflict()
    {
        var db = new FakeDatabase();
        var handler = db.Handler();
        var first = await handler.HandleAsync(Ctx("k-7"), new CreatePingRequest("  x  "), CancellationToken.None);
        var second = await handler.HandleAsync(Ctx("k-7"), new CreatePingRequest("  x  "), CancellationToken.None);
        Check.Equal(first.Id, second.Id, "fingerprint is of the request as sent");
    }

    [Test]
    public async Task Another_user_reusing_the_key_gets_his_own_result()
    {
        var db = new FakeDatabase();
        var handler = db.Handler();
        var a = await handler.HandleAsync(Ctx("shared", actor: "userA", onBehalfOf: "userA"), new CreatePingRequest("x"), CancellationToken.None);
        var b = await handler.HandleAsync(Ctx("shared", actor: "userB", onBehalfOf: "userB"), new CreatePingRequest("x"), CancellationToken.None);
        Check.True(a.Id != b.Id, "scope includes the actor");
        Check.Equal(2, db.Audit.Count, "each user has an audit line");
    }

    [Test]
    public async Task Simultaneous_retry_that_loses_the_race_returns_the_winners_result()
    {
        var db = new FakeDatabase();
        var handler = db.Handler();
        // Both requests passed FindAsync before either committed: the race is injected at commit time.
        db.BeforeNextCommit = () => db.CommitDirectly("tenant-a/u1/ping.create/k-8", new CreatePingRequest("a"));
        var result = await handler.HandleAsync(Ctx("k-8"), new CreatePingRequest("a"), CancellationToken.None);
        Check.Equal(db.WinnerId, result.Id, "loser answers with the winner's id");
        Check.Equal(1, db.Entries.Count, "one entry");
        Check.Equal(1, db.Outbox.Count, "one event");
    }

    [Test]
    public async Task Simultaneous_request_with_same_key_but_other_body_is_a_conflict()
    {
        var db = new FakeDatabase();
        var handler = db.Handler();
        db.BeforeNextCommit = () => db.CommitDirectly("tenant-a/u1/ping.create/k-9", new CreatePingRequest("other"));
        await Check.ThrowsAsync<IdempotencyConflictException>(
            () => handler.HandleAsync(Ctx("k-9"), new CreatePingRequest("a"), CancellationToken.None), "race with a different body");
        Check.Equal(1, db.Entries.Count, "only the winner's entry");
    }

    private sealed class FakeDatabase : IPingRepository, IUnitOfWork, IIdempotencyStore, IClock
    {
        private readonly List<PingEntry> _pendingEntries = [];
        private readonly List<AuditEntry> _pendingAudit = [];
        private readonly List<OutboxMessage> _pendingOutbox = [];
        private readonly List<(string Key, IdempotentOutcome Outcome)> _pendingOutcomes = [];
        private readonly Dictionary<string, IdempotentOutcome> _outcomes = new(StringComparer.Ordinal);

        public bool FailCommit { get; init; }

        public Action? BeforeNextCommit { get; set; }

        public Guid WinnerId { get; private set; }

        public int Commits { get; private set; }

        public List<PingEntry> Entries { get; } = [];

        public List<AuditEntry> Audit { get; } = [];

        public List<OutboxMessage> Outbox { get; } = [];

        public DateTimeOffset UtcNow => new(2026, 11, 24, 12, 0, 0, TimeSpan.Zero);

        public CreatePingHandler Handler() => new(this, this, this, this);

        public void Add(string tenant, PingEntry entry) => _pendingEntries.Add(entry);

        void IUnitOfWork.Audit(AuditEntry entry) => _pendingAudit.Add(entry);

        public void Enqueue(OutboxMessage message) => _pendingOutbox.Add(message);

        public void RecordOutcome(IdempotencyScope scope, IdempotentOutcome outcome)
            => _pendingOutcomes.Add((ScopeKey(scope), outcome));

        /// <summary>Simulates another transaction that commits first (a concurrent retry).</summary>
        public void CommitDirectly(string scopeKey, CreatePingRequest request)
        {
            var entry = PingEntry.Create(Guid.NewGuid(), request.Message, "u1", UtcNow);
            WinnerId = entry.Id;
            Entries.Add(entry);
            Outbox.Add(new OutboxMessage("ping.created", 1, scopeKey, "{}"));
            _outcomes[scopeKey] = new IdempotentOutcome(
                CreatePingHandler.Fingerprint(request),
                System.Text.Json.JsonSerializer.Serialize(new PingCreated(entry.Id, entry.Message, entry.CreatedAt)));
        }

        public Task CommitAsync(CancellationToken cancellationToken)
        {
            try
            {
                var race = BeforeNextCommit;
                BeforeNextCommit = null;
                race?.Invoke();
                if (FailCommit)
                {
                    throw new InvalidOperationException("simulated database failure");
                }

                // Unique constraint on the idempotency scope, as the real table will have.
                if (_pendingOutcomes.Any(o => _outcomes.ContainsKey(o.Key)))
                {
                    throw new IdempotencyKeyTakenException("unique violation on idempotency scope");
                }

                Commits++;
                Entries.AddRange(_pendingEntries);
                Audit.AddRange(_pendingAudit);
                Outbox.AddRange(_pendingOutbox);
                foreach (var (key, outcome) in _pendingOutcomes)
                {
                    _outcomes[key] = outcome;
                }

                return Task.CompletedTask;
            }
            finally
            {
                _pendingEntries.Clear();
                _pendingAudit.Clear();
                _pendingOutbox.Clear();
                _pendingOutcomes.Clear();
            }
        }

        public Task<IdempotentOutcome?> FindAsync(IdempotencyScope scope, CancellationToken cancellationToken)
            => Task.FromResult(_outcomes.TryGetValue(ScopeKey(scope), out var o) ? o : null);

        private static string ScopeKey(IdempotencyScope s) => $"{s.Tenant}/{s.Actor}/{s.Operation}/{s.Key.Value}";
    }
}
