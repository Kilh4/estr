using System.Security.Cryptography;
using System.Text;
using Estr.Persistence;

namespace Estr.UnitTests;

/// <summary>TD-010: role passwords travel as a SCRAM-SHA-256 verifier computed on the client (RFC 5802, RFC 7677).</summary>
public sealed class ScramVerifierTests
{
    // RFC 7677 §3: user "user", password "pencil", these nonces, salt and 4096 iterations.
    private const string Salt = "W22ZaJ0SNY7soEsUEjb6gQ==";
    private const string ClientFirstBare = "n=user,r=rOprNGfwEbeRWgbNEkqO";
    private const string ServerFirst = "r=rOprNGfwEbeRWgbNEkqO%hvYDpWUa2RaTCAfuxFIlj)hNlF$k0,s=W22ZaJ0SNY7soEsUEjb6gQ==,i=4096";
    private const string ClientFinalWithoutProof = "c=biws,r=rOprNGfwEbeRWgbNEkqO%hvYDpWUa2RaTCAfuxFIlj)hNlF$k0";

    private static byte[] AuthMessage => Encoding.UTF8.GetBytes($"{ClientFirstBare},{ServerFirst},{ClientFinalWithoutProof}");

    [Fact]
    public void Keys_reproduce_the_client_proof_and_server_signature_published_in_rfc_7677()
    {
        var (clientKey, storedKey, serverKey) = ScramVerifier.Keys("pencil", Convert.FromBase64String(Salt), 4096);

        var clientSignature = HMACSHA256.HashData(storedKey, AuthMessage);
        var proof = clientKey.Zip(clientSignature, (a, b) => (byte)(a ^ b)).ToArray();
        Assert.Equal("dHzbZapWIk4jUhN+Ute9ytag9zjfMHgsqmmiz7AndVQ=", Convert.ToBase64String(proof));
        Assert.Equal("6rriTRBi23WpRR/wtup+mMhUZUn/dB5nLTJRsjl95G4=", Convert.ToBase64String(HMACSHA256.HashData(serverKey, AuthMessage)));
    }

    [Fact]
    public void Verifier_has_the_exact_postgresql_format_for_the_rfc_vector()
    {
        var verifier = ScramVerifier.Create("pencil", Convert.FromBase64String(Salt), 4096);
        Assert.Equal(
            "SCRAM-SHA-256$4096:W22ZaJ0SNY7soEsUEjb6gQ==$WG5d8oPm3OtcPnkdi4Uo7BkeZkBFzpcXkuLmtbsT4qY=:wfPLwcE6nTWhTAmQ7tl2KeoiWGPlZqQxSrmfPwDl2dU=",
            verifier);
        Assert.True(ScramVerifier.IsVerifier(verifier));
    }

    [Fact]
    public void Each_verifier_has_its_own_random_salt_and_never_contains_the_password()
    {
        const string password = "0123456789abcdef0123456789abcdef";
        var a = ScramVerifier.Create(password);
        var b = ScramVerifier.Create(password);
        Assert.NotEqual(a, b);
        Assert.DoesNotContain(password, a, StringComparison.Ordinal);
        Assert.True(ScramVerifier.IsVerifier(a));
        Assert.DoesNotContain("'", a, StringComparison.Ordinal);   // safe as a SQL literal
    }

    [Fact]
    public void Fewer_than_4096_iterations_or_a_short_salt_are_refused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ScramVerifier.Create("pencil", Convert.FromBase64String(Salt), 4095));
        Assert.Throws<ArgumentException>(() => ScramVerifier.Create("pencil", new byte[8], 4096));
    }

    [Theory]
    [InlineData("كلمة-مرور-عربية-طويلة")]
    [InlineData("has a space in it 1234")]
    public void A_password_postgresql_would_saslprep_differently_is_refused_not_silently_mis_hashed(string password)
    {
        Assert.Throws<ArgumentException>(() => ScramVerifier.Create(password));
    }

    [Theory]
    [InlineData("plain-password-not-a-verifier")]
    [InlineData("SCRAM-SHA-256$1000:W22ZaJ0SNY7soEsUEjb6gQ==$WG5d8oPm3OtcPnkdi4Uo7BkeZkBFzpcXkuLmtbsT4qY=:wfPLwcE6nTWhTAmQ7tl2KeoiWGPlZqQxSrmfPwDl2dU=")]
    [InlineData("SCRAM-SHA-256$4096:W22ZaJ0SNY7soEsUEjb6gQ==$WG5d8oPm3OtcPnkdi4Uo7BkeZkBFzpcXkuLmtbsT4qY=")]
    [InlineData("md5abcdef")]
    public void Anything_but_a_complete_verifier_is_not_taken_for_one(string text)
    {
        Assert.False(ScramVerifier.IsVerifier(text));
    }
}
