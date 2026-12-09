using Estr.Testing;

namespace Estr.GoldenTests;

public sealed class GoldenSuite(ITestOutputHelper output)
{
    private static readonly string GoldenDir = Path.Combine(RepoPaths.Root, "golden");

    /// <summary>Drivers register here as slices are built. None exists in phase 0, so every case reports what is missing.</summary>
    private static readonly IGoldenDriver[] Drivers = [];

    public static TheoryData<string> Cases()
    {
        var data = new TheoryData<string>();
        foreach (var c in GoldenCase.LoadAll(GoldenDir))
        {
            data.Add(c.File);
        }

        return data;
    }

    [Fact]
    public void Golden_cases_are_found()
    {
        Assert.NotEmpty(GoldenCase.LoadAll(GoldenDir));
    }

    [Theory]
    [MemberData(nameof(Cases))]
    [Trait("Category", "Golden")]
    public async Task Golden_case(string file)
    {
        var golden = GoldenCase.LoadAll(GoldenDir).Single(c => c.File == file);
        var result = await new GoldenCaseRunner(Drivers).RunAsync(golden, TestContext.Current.CancellationToken);
        foreach (var p in result.Problems)
        {
            output.WriteLine(p);
        }

        switch (result.Verdict)
        {
            case GoldenVerdict.Passed:
                return;
            case GoldenVerdict.NotBuilt:
                Assert.Fail($"{golden.Id}: لم يُبنَ بعد — {string.Join("; ", result.Problems)}");
                break;
            case GoldenVerdict.Decision:
                Assert.Skip($"{golden.Id}: حالة قرار (kind: decision) — لا سلوك يُشغَّل ({golden.File})");
                break;
            case GoldenVerdict.NeedsExample:
                Assert.Fail($"{golden.Id}: بحاجة إلى مثال محسوب قبل البناء ({golden.File})");
                break;
            default:
                Assert.Fail($"{golden.Id}: {string.Join("; ", result.Problems)}");
                break;
        }
    }
}
