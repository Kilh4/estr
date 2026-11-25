using Estr.Application;

namespace Estr.UnitTests;

/// <summary>The idempotency fingerprint is bound to the actor (review finding 7); the same key from another user is refused, never replayed.</summary>
public sealed class RequestFingerprintTests
{
    private static readonly string Body = RequestFingerprint.Of(new { message = "مرحبا" });

    [Fact]
    public void Different_actors_with_the_same_body_get_different_fingerprints()
    {
        var a = RequestFingerprint.ForActor("user:11111111-1111-1111-1111-111111111111", Body);
        var b = RequestFingerprint.ForActor("user:22222222-2222-2222-2222-222222222222", Body);
        Assert.NotEqual(a, b);
    }

    [Fact]
    public void The_same_actor_and_body_give_a_stable_fingerprint()
    {
        var first = RequestFingerprint.ForActor("user:11111111-1111-1111-1111-111111111111", Body);
        var second = RequestFingerprint.ForActor("user:11111111-1111-1111-1111-111111111111", RequestFingerprint.Of(new { message = "مرحبا" }));
        Assert.Equal(first, second);
        Assert.Equal(64, first.Length);
        Assert.Matches("^[0-9a-f]{64}$", first);
    }

    [Fact]
    public void The_same_actor_with_a_different_body_gets_a_different_fingerprint()
    {
        var other = RequestFingerprint.Of(new { message = "غير ذلك" });
        Assert.NotEqual(
            RequestFingerprint.ForActor("user:1", Body),
            RequestFingerprint.ForActor("user:1", other));
    }

    [Fact]
    public void The_actor_and_the_body_cannot_trade_characters_to_collide()
    {
        // the length prefix keeps ("ab", "c|d") apart from ("ab|c", "d")
        Assert.NotEqual(RequestFingerprint.ForActor("ab", "c|d"), RequestFingerprint.ForActor("ab|c", "d"));
    }
}
