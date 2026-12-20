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

    [Theory]
    [InlineData("{}")]
    [InlineData("{ \"name\": \"other app\", \"theme\": \"dark\" }")]
    public void Load_ValidJsonWithoutKnownKeys_IsRejectedAsNotASettingsFile(string content)
    {
        File.WriteAllText(FilePath(), content);
        var service = Create();

        var settings = service.Load();

        Assert.Equal(AppSettings.Default, settings);
        Assert.Contains("設定檔", service.LastLoadError);
    }

    [Fact]
    public void Load_LegacyMinimizeToTrayKey_IsIgnored()
    {
        File.WriteAllText(FilePath(), "{ \"General\": { \"MinimizeToTray\": false, \"StartWithWindows\": true } }");
        var service = Create();

        var settings = service.Load();

        Assert.Null(service.LastLoadError);
        Assert.True(settings.General.StartWithWindows);
    }

    [Fact]
    public void Import_KnownKeyInDifferentCase_IsAccepted()
    {
        var service = Create();
        var path = FilePath("lower.json");
        File.WriteAllText(path, "{ \"pollintervalms\": 1200, \"unknown\": 1 }");

        Assert.True(service.Import(path));

        Assert.Equal(1200, service.Current.PollIntervalMs);
    }

    [Fact]
    public void Window_DefaultsToNull_AndOldFilesWithoutItStillLoad()
    {
        File.WriteAllText(FilePath(), "{ \"PollIntervalMs\": 1200 }");
        var service = Create();

        var settings = service.Load();

        Assert.Null(settings.Window);
        Assert.Equal(1200, settings.PollIntervalMs);
    }

    [Fact]
    public void Window_SaveThenLoad_RoundTrips()
    {
        var window = new WindowSettings { X = 120, Y = -30, Width = 800, Height = 650, Maximized = true };
        var service = Create();
        service.Update(AppSettings.Default with { Window = window });
        Assert.True(service.Save());

        var loaded = Create().Load();

        Assert.Equal(window, loaded.Window);
    }

    [Theory]
    [InlineData(0, 0, 0, 0)]
    [InlineData(0, 0, 100, 100)]
    [InlineData(0, 0, -800, 600)]
    [InlineData(0, 0, 800, 99999)]
    [InlineData(1_000_000, 0, 800, 600)]
    public void Window_ImplausibleGeometry_IsDroppedByUpdate(int x, int y, int width, int height)
    {
        var service = Create();

        service.Update(AppSettings.Default with { Window = new WindowSettings { X = x, Y = y, Width = width, Height = height } });

        Assert.Null(service.Current.Window);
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

    [Fact]
    public void Export_WritesReadableJsonWithEnumNames()
    {
        var source = Create();
        source.Update(AppSettings.Default with { CleanActions = CleanActions.All });
        var exportPath = FilePath("export.json");

        Assert.True(source.Export(exportPath));

        var text = File.ReadAllText(exportPath);
        using var doc = System.Text.Json.JsonDocument.Parse(text);
        Assert.Equal(System.Text.Json.JsonValueKind.String, doc.RootElement.GetProperty("CleanActions").ValueKind);
        Assert.Equal("All", doc.RootElement.GetProperty("CleanActions").GetString());
        Assert.Contains(Environment.NewLine, text);
        Assert.False(File.Exists(exportPath + ".tmp"));
    }

    [Fact]
    public void Export_DoesNotChangeCurrentOrSettingsFile()
    {
        var service = Create();
        service.Update(AppSettings.Default.AddExclusion("game"));
        Assert.True(service.Save());
        var before = File.ReadAllText(FilePath());

        Assert.True(service.Export(FilePath("copy.json")));

        Assert.Equal(before, File.ReadAllText(FilePath()));
        Assert.Equal(new[] { "game" }, service.Current.UserExclusions);
    }

    [Fact]
    public void Export_ToUnwritableLocation_ReturnsFalseWithoutThrowing()
    {
        var service = Create();
        var blocker = FilePath("blocker");
        File.WriteAllText(blocker, "x");

        // A directory path as the target, and a "directory" that is really a file: both must fail cleanly.
        Directory.CreateDirectory(FilePath("asdir"));
        Assert.False(service.Export(FilePath("asdir")));
        Assert.NotNull(service.LastSaveError);
        Assert.False(service.Export(Path.Combine(blocker, "child.json")));
        Assert.NotNull(service.LastSaveError);
        Assert.False(service.Export(new string('a', 400) + ":?*.json"));
        Assert.NotNull(service.LastSaveError);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("null")]
    [InlineData("not json at all")]
    [InlineData("[1,2,3]")]
    [InlineData("{ \"CleanActions\": \"Bogus\" }")]
    [InlineData("{}")]
    [InlineData("{ \"name\": \"other app\", \"version2\": 3 }")]
    [InlineData("\"just a string\"")]
    [InlineData("42")]
    public void Import_InvalidContent_KeepsCurrentAndReportsError(string content)
    {
        var service = Create();
        service.Update(AppSettings.Default.AddExclusion("keepme") with { PollIntervalMs = 1100 });
        var path = FilePath("bad.json");
        File.WriteAllText(path, content);

        Assert.False(service.Import(path));

        Assert.NotNull(service.LastLoadError);
        Assert.Equal(new[] { "keepme" }, service.Current.UserExclusions);
        Assert.Equal(1100, service.Current.PollIntervalMs);
    }

    [Fact]
    public void Import_BinaryFile_KeepsCurrentAndDoesNotThrow()
    {
        var service = Create();
        service.Update(AppSettings.Default.AddExclusion("keepme"));
        var path = FilePath("image.json");
        File.WriteAllBytes(path, new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0xFF, 0xFE });

        Assert.False(service.Import(path));
        Assert.Equal(new[] { "keepme" }, service.Current.UserExclusions);
    }

    [Fact]
    public void Import_BuiltInExclusions_AreNotKeptAsUserItems()
    {
        var path = FilePath("withdefaults.json");
        File.WriteAllText(
            path,
            "{ \"UserExclusions\": [ \"explorer\", \"DWM.EXE\", \"System\", \"Registry\", \"game.exe\", \"Game\" ] }");
        var service = Create();

        Assert.True(service.Import(path));

        Assert.Equal(new[] { "game" }, service.Current.UserExclusions);
        Assert.Contains("explorer.exe", service.Current.EffectiveExclusions, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void Import_OutOfRangeAndBadHotkey_AreSanitized()
    {
        var path = FilePath("odd.json");
        File.WriteAllText(
            path,
            "{ \"PollIntervalMs\": 5, \"AutoClean\": { \"ThresholdPercent\": 5, \"CooldownSeconds\": -3 }, \"General\": { \"Hotkey\": \"Banana\" } }");
        var service = Create();

        Assert.True(service.Import(path));

        Assert.Equal(AppSettings.MinPollIntervalMs, service.Current.PollIntervalMs);
        Assert.Equal(50, service.Current.AutoClean.ThresholdPercent);
        Assert.Equal(0, service.Current.AutoClean.CooldownSeconds);
        Assert.Equal(AppSettings.Default.General.Hotkey, service.Current.General.Hotkey);
    }

    [Fact]
    public void ExportThenImport_PreservesEveryField()
    {
        var original = AppSettings.Default.AddExclusion("game").AddExclusion("中文程式") with
        {
            PollIntervalMs = 1200,
            CleanActions = CleanActions.All,
            AutoClean = new AutoCleanSettings
            {
                Enabled = true,
                ThresholdPercent = 77,
                ThresholdSeconds = 9,
                ScheduleEnabled = true,
                ScheduleMinutes = 15,
                CooldownSeconds = 120,
            },
            General = new GeneralSettings { StartWithWindows = true, HotkeyEnabled = false },
        };
        var source = Create();
        source.Update(original);
        var path = FilePath("full.json");
        Assert.True(source.Export(path));

        var target = Create("other.json");
        Assert.True(target.Import(path));

        Assert.Equal(original.PollIntervalMs, target.Current.PollIntervalMs);
        Assert.Equal(original.CleanActions, target.Current.CleanActions);
        Assert.Equal(original.AutoClean, target.Current.AutoClean);
        Assert.Equal(original.General, target.Current.General);
        Assert.Equal(original.UserExclusions, target.Current.UserExclusions);
    }
}
