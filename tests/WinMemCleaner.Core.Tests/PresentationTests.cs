using WinMemCleaner.Core.Models;
using WinMemCleaner.Core.Presentation;

namespace WinMemCleaner.Core.Tests;

public class UsageLevelClassifierTests
{
    [Theory]
    [InlineData(0, UsageLevel.Normal)]
    [InlineData(69.9, UsageLevel.Normal)]
    [InlineData(70, UsageLevel.Warning)]
    [InlineData(84.9, UsageLevel.Warning)]
    [InlineData(85, UsageLevel.High)]
    [InlineData(100, UsageLevel.High)]
    [InlineData(250, UsageLevel.High)]
    [InlineData(-5, UsageLevel.Normal)]
    [InlineData(double.NaN, UsageLevel.Normal)]
    public void Classify_UsesBoundaries(double percent, UsageLevel expected) =>
        Assert.Equal(expected, UsageLevelClassifier.Classify(percent));
}

public class CleanPresetsDescribeTests
{
    [Fact]
    public void Describe_CoversEverySingleAction() =>
        Assert.All(CleanPresets.SingleActions, action =>
        {
            var info = CleanPresets.Describe(action);
            Assert.False(string.IsNullOrWhiteSpace(info.Scope));
            Assert.False(string.IsNullOrWhiteSpace(info.Impact));
        });
}

public class ByteFormatterTests
{
    [Theory]
    [InlineData(0, "0 B")]
    [InlineData(1023, "1023 B")]
    [InlineData(1024, "1.0 KB")]
    [InlineData(1_572_864, "1.5 MB")]
    [InlineData(1_073_741_824, "1.0 GB")]
    [InlineData(-1_572_864, "-1.5 MB")]
    [InlineData(2_199_023_255_552, "2.0 TB")]
    public void Format_PicksUnit(long bytes, string expected) => Assert.Equal(expected, ByteFormatter.Format(bytes));
}

public class TrayTextFormatterTests
{
    private static MemorySnapshot Snapshot(long total, long available) => new(total, available, 0, 0, 0, null);

    [Theory]
    [InlineData(0, "0")]
    [InlineData(67.5, "68")]
    [InlineData(67.4, "67")]
    [InlineData(99.6, "99")]
    [InlineData(100, "99")]
    [InlineData(-3, "0")]
    [InlineData(double.NaN, "0")]
    public void IconText_RoundsAndClamps(double percent, string expected) =>
        Assert.Equal(expected, TrayTextFormatter.IconText(percent));

    [Fact]
    public void Tooltip_WithoutLastClean_SaysNotCleaned()
    {
        var text = TrayTextFormatter.Tooltip(Snapshot(16L << 30, 4L << 30), null);

        Assert.Contains("75%", text);
        Assert.Contains("4.0 GB / 總共 16.0 GB", text);
        Assert.Contains("尚未清理", text);
    }

    [Fact]
    public void Tooltip_WithLastClean_ShowsTimeAndFreed()
    {
        var at = new DateTimeOffset(2026, 12, 20, 14, 3, 22, TimeSpan.Zero);
        var text = TrayTextFormatter.Tooltip(Snapshot(16L << 30, 4L << 30), new LastCleanSummary(at, 320L << 20));

        Assert.Contains("14:03:22", text);
        Assert.Contains("320.0 MB", text);
    }

    [Fact]
    public void Tooltip_NeverExceedsLimit()
    {
        var at = DateTimeOffset.UtcNow;
        var text = TrayTextFormatter.Tooltip(Snapshot(long.MaxValue, 0), new LastCleanSummary(at, long.MinValue + 1));

        Assert.True(text.Length <= TrayTextFormatter.MaxTooltipLength);
    }
}

public class CleanPresetsTests
{
    [Fact]
    public void Light_EqualsDefaultSettingsActions() =>
        Assert.Equal(AppSettings.Default.CleanActions, CleanPresets.Light.Actions);

    [Fact]
    public void Match_RoundTripsEveryPreset()
    {
        foreach (var preset in CleanPresets.All)
        {
            Assert.Equal(preset, CleanPresets.Match(preset.Actions));
            Assert.Equal(preset.Name, CleanPresets.MatchName(preset.Actions));
        }
    }

    [Fact]
    public void Match_UnknownCombination_IsCustom()
    {
        Assert.Null(CleanPresets.Match(CleanActions.CombinedPage));
        Assert.Equal(CleanPresets.CustomName, CleanPresets.MatchName(CleanActions.None));
    }

    [Fact]
    public void SingleActions_CoverAllAndHaveNames()
    {
        Assert.Equal(CleanActions.All, CleanPresets.SingleActions.Aggregate(CleanActions.None, (a, b) => a | b));
        Assert.All(CleanPresets.SingleActions, a => Assert.DoesNotContain(",", CleanPresets.DisplayName(a)));
    }
}

public class CleanResultFormatterTests
{
    private static MemorySnapshot Snap(long available) => new(16_000_000_000, available, 0, 0, 0, null);

    private static CleanResult Result(long before, long after, params CleanStepResult[] steps) =>
        new(Snap(before), Snap(after), TimeSpan.FromMilliseconds(820), steps);

    [Fact]
    public void Summary_AllSucceeded()
    {
        var result = Result(
            1L << 30,
            2L << 30,
            new CleanStepResult(CleanActions.Standby, NativeResult.Ok()),
            new CleanStepResult(CleanActions.ModifiedPage, NativeResult.Ok()));

        Assert.Equal("淨釋放 1.0 GB · 0.8 秒 · 2/2 項成功", CleanResultFormatter.Summary(result));
    }

    [Fact]
    public void Summary_PartialFailureAndNegativeFreed()
    {
        var result = Result(
            2L << 30,
            1L << 30,
            new CleanStepResult(CleanActions.Standby, NativeResult.Fail(5)),
            new CleanStepResult(CleanActions.ModifiedPage, NativeResult.Ok()));

        Assert.Equal("淨釋放 -1.0 GB · 0.8 秒 · 1/2 項成功", CleanResultFormatter.Summary(result));
    }

    private static CleanResult WithStandby(long? before, long? after) =>
        new(
            new MemorySnapshot(16_000_000_000, 8_000_000_000, 0, 0, 0, before),
            new MemorySnapshot(16_000_000_000, 8_034_000_000, 0, 0, 0, after),
            TimeSpan.FromMilliseconds(480),
            new[] { new CleanStepResult(CleanActions.Standby, NativeResult.Ok()) });

    [Fact]
    public void Summary_StandbyClearedAboveThreshold_MentionsIt()
    {
        var summary = CleanResultFormatter.Summary(WithStandby(4L << 30, 0));

        Assert.EndsWith(" · 另清除 Standby 4.0 GB", summary);
    }

    [Theory]
    [InlineData(4L << 30, 4L << 30)]
    [InlineData(100L << 20, 60L << 20)]
    [InlineData(1L << 30, 2L << 30)]
    [InlineData(null, 0L)]
    [InlineData(4L << 30, null)]
    public void Summary_StandbyUnchangedSmallGrownOrUnknown_HasNoStandbyNote(long? before, long? after)
    {
        Assert.DoesNotContain("Standby", CleanResultFormatter.Summary(WithStandby(before, after)));
    }

    [Fact]
    public void StandbyClearedBytes_IsBeforeMinusAfter_OrNullWhenUnknown()
    {
        Assert.Equal(300L, WithStandby(500, 200).StandbyClearedBytes);
        Assert.Null(WithStandby(null, 200).StandbyClearedBytes);
        Assert.Null(WithStandby(500, null).StandbyClearedBytes);
    }

    [Fact]
    public void StepLine_ShowsFailureCode()
    {
        var line = CleanResultFormatter.StepLine(new CleanStepResult(CleanActions.Standby, NativeResult.Fail(5, "denied")));

        Assert.Equal("Standby List:失敗(代碼 5,denied)", line);
    }

    [Fact]
    public void StepLine_WorkingSetsShowsCounts()
    {
        var step = new CleanStepResult(CleanActions.ProcessWorkingSets, NativeResult.Ok(), 10, 2, new[] { "dwm.exe" });

        Assert.Equal("Process Working Sets:成功(已處理 10、失敗 2、排除 1)", CleanResultFormatter.StepLine(step));
    }
}

public class HotkeyParserTests
{
    [Theory]
    [InlineData("Ctrl+Alt+M", "Ctrl+Alt+M")]
    [InlineData("alt + ctrl + m", "Ctrl+Alt+M")]
    [InlineData("Control+Shift+F12", "Ctrl+Shift+F12")]
    [InlineData("win+1", "Win+1")]
    [InlineData("Ctrl+F24", "Ctrl+F24")]
    public void TryParse_AcceptsAndNormalizes(string input, string expected)
    {
        Assert.True(HotkeyParser.TryParse(input, out var hotkey));
        Assert.Equal(expected, hotkey.ToString());
        Assert.True(HotkeyParser.TryParse(hotkey.ToString(), out var again));
        Assert.Equal(hotkey, again);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("M")]
    [InlineData("Ctrl+Alt")]
    [InlineData("Ctrl+Ctrl+M")]
    [InlineData("Ctrl+M+N")]
    [InlineData("Ctrl+F25")]
    [InlineData("Ctrl+Space")]
    [InlineData("Ctrl++M")]
    [InlineData("Ctrl+Alt+")]
    public void TryParse_RejectsInvalid(string? input) => Assert.False(HotkeyParser.TryParse(input, out _));

    [Fact]
    public void TryParse_MapsToWin32Values()
    {
        Assert.True(HotkeyParser.TryParse("Ctrl+Alt+M", out var hotkey));
        Assert.Equal(2 | 1, (int)hotkey.Modifiers);
        Assert.Equal(0x4D, hotkey.VirtualKey);

        Assert.True(HotkeyParser.TryParse("Shift+F1", out var f1));
        Assert.Equal(0x70, f1.VirtualKey);
    }

    [Fact]
    public void TryCreate_RequiresModifierAndSupportedKey()
    {
        Assert.False(HotkeyParser.TryCreate(HotkeyModifiers.None, 'A', out _));
        Assert.False(HotkeyParser.TryCreate(HotkeyModifiers.Control, 0x20, out _));
        Assert.True(HotkeyParser.TryCreate(HotkeyModifiers.Control, 'A', out _));
    }

    [Fact]
    public void Default_IsValid() => Assert.True(HotkeyParser.TryParse(Hotkey.Default.ToString(), out _));
}

public class OperationLogTests
{
    [Fact]
    public void Add_KeepsOrderAndTrimsOldest()
    {
        var log = new OperationLog(3);
        for (var i = 1; i <= 5; i++)
        {
            log.Info($"m{i}");
        }

        Assert.Equal(new[] { "m3", "m4", "m5" }, log.Snapshot().Select(e => e.Message));
    }

    [Fact]
    public void Add_RaisesEventWithLevel()
    {
        var log = new OperationLog();
        LogEntry? seen = null;
        log.Added += e => seen = e;

        log.Warning("careful");

        Assert.Equal(LogLevel.Warning, seen?.Level);
        Assert.Equal("careful", seen?.Message);
    }

    [Fact]
    public void FaultySubscriber_DoesNotBreakWriter()
    {
        var log = new OperationLog();
        log.Added += _ => throw new InvalidOperationException();

        log.Error("x");

        Assert.Single(log.Snapshot());
    }

    [Fact]
    public void ConcurrentWrites_RespectCapacity()
    {
        var log = new OperationLog(50);

        Parallel.For(0, 1000, i => log.Info(i.ToString()));

        Assert.Equal(50, log.Snapshot().Count);
    }
}
