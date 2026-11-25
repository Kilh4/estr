using Estr.Platform.Identity.Infrastructure;

namespace Estr.UnitTests;

/// <summary>The Domain gets the common-password list as data; the Infrastructure loader reads the whole embedded list once.</summary>
public sealed class CommonPasswordsFileTests
{
    [Fact]
    public void The_loader_reads_the_full_embedded_list()
    {
        var list = CommonPasswordsFile.Load();
        Assert.True(list.Count >= 34, $"expected the whole list, got {list.Count}");
        Assert.True(list.Contains("password123456"));
        Assert.True(list.Contains("password2025"), "the last line must be read too");
        Assert.True(list.Contains("qwertyuiopas"), "a known common entry must be present");
        Assert.False(list.Contains("a-genuinely-long-unusual-phrase-2026"));
    }

    [Fact]
    public void The_list_is_loaded_once_and_cached() =>
        Assert.Same(CommonPasswordsFile.Load(), CommonPasswordsFile.Load());
}
