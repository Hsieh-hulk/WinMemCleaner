using WinMemCleaner.Core.Services;

namespace WinMemCleaner.Core.Tests;

public class ProcessExclusionFilterTests
{
    [Theory]
    [InlineData("System")]
    [InlineData("Registry")]
    [InlineData("dwm.exe")]
    [InlineData("dwm")]
    [InlineData("explorer.exe")]
    [InlineData("Explorer")]
    public void Defaults_AreExcluded(string name)
    {
        Assert.True(new ProcessExclusionFilter().IsExcluded(name));
    }

    [Theory]
    [InlineData("DWM.EXE")]
    [InlineData("  Explorer.Exe  ")]
    [InlineData("SYSTEM")]
    public void Matching_IsCaseInsensitive_AndNormalizesExe(string name)
    {
        Assert.True(new ProcessExclusionFilter().IsExcluded(name));
    }

    [Fact]
    public void UserExclusions_AreAppliedWithNormalization()
    {
        var filter = new ProcessExclusionFilter(new[] { "Game.EXE", "  ", "db" });

        Assert.True(filter.IsExcluded("game"));
        Assert.True(filter.IsExcluded("DB.exe"));
        Assert.False(filter.IsExcluded("notepad"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void EmptyInput_IsNotExcluded(string? name)
    {
        Assert.False(new ProcessExclusionFilter(new[] { "" }).IsExcluded(name));
    }
}
