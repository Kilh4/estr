using System.Text.Json;
using Estr.Platform.Workflow.Contracts;

namespace Estr.UnitTests;

/// <summary>
/// Workflow events moved a time field from DateTime to DateTimeOffset (the same ISO 8601 instant, "+00:00" where it was "Z").
/// The schema version stays 1 (contracts/README: tolerant readers). A payload written before the change must still read.
/// </summary>
public sealed class WorkflowEventCompatibilityTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private static readonly DateTimeOffset Due = new(2026, 11, 26, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void An_exception_raised_payload_written_before_the_change_with_Z_reads_as_the_same_instant()
    {
        const string old = """{"exceptionId":"11111111-1111-1111-1111-111111111111","kind":"workflow.no_approver","subjectId":"22222222-2222-2222-2222-222222222222","ownerUserId":null,"dueAt":"2026-11-26T08:00:00.1234560Z"}""";
        var read = JsonSerializer.Deserialize<ExceptionRaisedV1>(old, Web)!;
        Assert.Equal(Due.AddTicks(1_234_560), read.DueAt);
        Assert.Equal(TimeSpan.Zero, read.DueAt.Offset);
        Assert.Equal(1, read.SchemaVersion);
        Assert.Equal("workflow.exception.raised", read.EventType);
    }

    [Fact]
    public void A_payload_with_an_offset_reads_as_the_same_instant_and_a_new_one_writes_offset_zero()
    {
        const string plus = """{"exceptionId":"11111111-1111-1111-1111-111111111111","kind":"workflow.no_approver","subjectId":"22222222-2222-2222-2222-222222222222","ownerUserId":null,"dueAt":"2026-11-26T11:00:00+03:00"}""";
        Assert.Equal(Due, JsonSerializer.Deserialize<ExceptionRaisedV1>(plus, Web)!.DueAt);
        var written = JsonSerializer.Serialize(new ExceptionRaisedV1(Guid.NewGuid(), "workflow.no_approver", Guid.NewGuid(), null, Due), Web);
        Assert.Contains("\"dueAt\":\"2026-11-26T08:00:00+00:00\"", written, StringComparison.Ordinal);
    }
}
