using WinMemCleaner.Core.Models;
using WinMemCleaner.Core.Services;

namespace WinMemCleaner.Core.Tests;

public sealed class SettingsServiceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "wmc-tests-" + Guid.NewGuid().ToString("N"));

    public SettingsServiceTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string FilePath(string name = "settings.json") => Path.Combine(_dir, name);

    private SettingsService Create(string? name = null) => new(FilePath(name ?? "settings.json"));

    [Fact]
    public void Load_MissingFile_ReturnsDefaults()
    {
        var service = Create();

        var settings = service.Load();

        Assert.Equal(AppSettings.Default, settings);
        Assert.NotNull(service.LastLoadError);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("null")]
    [InlineData("not json at all")]
    [InlineData("{ \"PollIntervalMs\": 1500, ")]
    [InlineData("{ \"PollIntervalMs\": \"fast\" }")]
    [InlineData("{ \"CleanActions\": \"Bogus\" }")]
    [InlineData("[1,2,3]")]
    public void Load_CorruptFile_FallsBackToDefaultsWithoutThrowing(string content)
    {
        File.WriteAllText(FilePath(), content);
        var service = Create();

        var settings = service.Load();

        Assert.Equal(AppSettings.Default, settings);
        Assert.NotNull(service.LastLoadError);
    }

    [Fact]
    public void Load_BinaryGarbage_FallsBackToDefaults()
    {
        File.WriteAllBytes(FilePath(), new byte[] { 0xFF, 0xFE, 0x00, 0x9C, 0x01 });

        Assert.Equal(AppSettings.Default, Create().Load());
    }

    [Fact]
    public void SaveThenLoad_RoundTripsAllFields()
    {
        var original = new AppSettings
        {
            PollIntervalMs = 1200,
            CleanActions = CleanActions.Standby | CleanActions.CombinedPage,
            AutoClean = new AutoCleanSettings
            {
                ThresholdEnabled = true,
                ThresholdPercent = 90,
                ThresholdSeconds = 7,
                ScheduleEnabled = true,
                ScheduleMinutes = 15,
                CooldownSeconds = 120,
            },
            UserExclusions = new[] { "game", "code" },
        };
        var writer = Create();
        writer.Update(original);
        Assert.True(writer.Save());

        var loaded = Create().Load();

        Assert.Equal(original.PollIntervalMs, loaded.PollIntervalMs);
        Assert.Equal(original.CleanActions, loaded.CleanActions);
        Assert.Equal(original.AutoClean, loaded.AutoClean);
        Assert.Equal(original.UserExclusions, loaded.UserExclusions);
    }

    [Fact]
    public void Save_WritesReadableEnumNames_AndLeavesNoTempFile()
    {
        var service = Create();
        Assert.True(service.Save());

        var text = File.ReadAllText(FilePath());
        Assert.Contains("LowPriorityStandby", text);
        Assert.False(File.Exists(FilePath() + ".tmp"));
    }

    [Fact]
    public void Save_CreatesMissingDirectory()
    {
        var path = Path.Combine(_dir, "nested", "deeper", "settings.json");
        var service = new SettingsService(path);

        Assert.True(service.Save());
        Assert.True(File.Exists(path));
    }

    [Fact]
    public void Save_Failure_ReturnsFalseWithoutThrowing()
    {
        // A directory occupies the target path, so the final move must fail.
        Directory.CreateDirectory(FilePath());
        var service = Create();

        Assert.False(service.Save());
        Assert.NotNull(service.LastSaveError);
    }

    [Fact]
    public void Load_OutOfRangeValues_AreClamped()
    {
        File.WriteAllText(FilePath(), """
            { "PollIntervalMs": 5,
              "AutoClean": { "ThresholdPercent": 500, "ThresholdSeconds": -3, "ScheduleMinutes": 0, "CooldownSeconds": -1 } }
            """);

        var settings = Create().Load();

        Assert.Equal(AppSettings.MinPollIntervalMs, settings.PollIntervalMs);
        Assert.Equal(99, settings.AutoClean.ThresholdPercent);
        Assert.Equal(1, settings.AutoClean.ThresholdSeconds);
        Assert.Equal(1, settings.AutoClean.ScheduleMinutes);
        Assert.Equal(0, settings.AutoClean.CooldownSeconds);
    }

    [Fact]
    public void Load_PartialFile_FillsMissingFieldsWithDefaults()
    {
        File.WriteAllText(FilePath(), """{ "UserExclusions": ["steam"] }""");

        var settings = Create().Load();

        Assert.Equal(new[] { "steam" }, settings.UserExclusions);
        Assert.Equal(AppSettings.Default.PollIntervalMs, settings.PollIntervalMs);
    }

    [Fact]
    public void DefaultExclusions_AreNotPersisted_ButAlwaysEffective()
    {
        var service = Create();
        service.Save();

        Assert.DoesNotContain("explorer", File.ReadAllText(FilePath()), StringComparison.OrdinalIgnoreCase);
        var effective = service.Load().EffectiveExclusions;
        foreach (var name in ProcessExclusionFilter.DefaultExclusions)
        {
            Assert.Contains(name, effective);
        }
    }

    [Fact]
    public void Load_DefaultNamesInUserList_AreDroppedAndDuplicatesMerged()
    {
        File.WriteAllText(FilePath(), """{ "UserExclusions": ["Explorer.EXE", "game.exe", "GAME", "  ", "System"] }""");

        var settings = Create().Load();

        Assert.Equal(new[] { "game" }, settings.UserExclusions);
    }

    [Fact]
    public void Exclusions_CannotRemoveDefaults()
    {
        var settings = AppSettings.Default.AddExclusion("game");

        Assert.False(settings.TryRemoveExclusion("explorer.exe", out var afterDefault));
        Assert.Equal(settings, afterDefault);
        Assert.False(settings.TryRemoveExclusion("DWM", out _));
        Assert.True(settings.TryRemoveExclusion("GAME.exe", out var afterUser));
        Assert.Empty(afterUser.UserExclusions);
    }

    [Fact]
    public void AddExclusion_NormalizesAndDeduplicates()
    {
        var settings = AppSettings.Default
            .AddExclusion("Game.EXE")
            .AddExclusion("game")
            .AddExclusion("  ")
            .AddExclusion("dwm.exe");

        Assert.Equal(new[] { "Game" }, settings.UserExclusions);
    }

    [Fact]
    public void ExportThenImport_RoundTrips()
    {
        var source = Create();
        source.Update(AppSettings.Default.AddExclusion("game") with { PollIntervalMs = 1100 });
        var exportPath = FilePath("export.json");
        Assert.True(source.Export(exportPath));

        var target = Create("other.json");
        Assert.True(target.Import(exportPath));

        Assert.Equal(1100, target.Current.PollIntervalMs);
        Assert.Equal(new[] { "game" }, target.Current.UserExclusions);
    }

    [Fact]
    public void Import_BadFile_KeepsCurrentSettingsAndReturnsFalse()
    {
        var service = Create();
        service.Update(AppSettings.Default.AddExclusion("keepme"));
        var bad = FilePath("bad.json");
        File.WriteAllText(bad, "{{{ broken");

        Assert.False(service.Import(bad));
        Assert.Equal(new[] { "keepme" }, service.Current.UserExclusions);
        Assert.False(service.Import(FilePath("missing.json")));
        Assert.Equal(new[] { "keepme" }, service.Current.UserExclusions);
    }
}
