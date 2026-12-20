using System.Xml.Linq;
using WinMemCleaner.Core.Services;

namespace WinMemCleaner.Core.Tests;

public class StartupTaskDefinitionTests
{
    private static readonly XNamespace Ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";

    [Fact]
    public void BuildXml_DisablesExecutionLimitAndBatteryRestrictions()
    {
        var doc = XDocument.Parse(StartupTaskDefinition.BuildXml(@"C:\Tools\WinMemCleaner.exe", @"PC\user"));
        var settings = doc.Root!.Element(Ns + "Settings")!;

        Assert.Equal("PT0S", settings.Element(Ns + "ExecutionTimeLimit")!.Value);
        Assert.Equal("false", settings.Element(Ns + "DisallowStartIfOnBatteries")!.Value);
        Assert.Equal("false", settings.Element(Ns + "StopIfGoingOnBatteries")!.Value);
        Assert.Equal("IgnoreNew", settings.Element(Ns + "MultipleInstancesPolicy")!.Value);
    }

    [Fact]
    public void BuildXml_RunsElevatedInteractivelyForTheGivenUserWithMinimizedArgument()
    {
        var doc = XDocument.Parse(StartupTaskDefinition.BuildXml(@"C:\Tools\WinMemCleaner.exe", @"PC\user"));
        var principal = doc.Descendants(Ns + "Principal").Single();

        Assert.Equal("HighestAvailable", principal.Element(Ns + "RunLevel")!.Value);
        Assert.Equal("InteractiveToken", principal.Element(Ns + "LogonType")!.Value);
        Assert.Equal(@"PC\user", principal.Element(Ns + "UserId")!.Value);
        Assert.Equal(@"PC\user", doc.Descendants(Ns + "LogonTrigger").Single().Element(Ns + "UserId")!.Value);
        Assert.Equal("--minimized", doc.Descendants(Ns + "Arguments").Single().Value);
    }

    [Theory]
    [InlineData(@"C:\Program Files\Win Mem\WinMemCleaner.exe")]
    [InlineData(@"D:\工具\記憶體清理\WinMemCleaner.exe")]
    [InlineData(@"C:\a&b<c>\d'e""f\WinMemCleaner.exe")]
    public void BuildXml_ThenTryGetCommand_RoundTripsPath(string path)
    {
        var xml = StartupTaskDefinition.BuildXml(path, @"PC\user");

        Assert.True(StartupTaskDefinition.TryGetCommand(xml, out var command));
        Assert.Equal(path, command);
    }

    [Fact]
    public void TryGetCommand_StripsQuotesAroundCommand()
    {
        var xml = StartupTaskDefinition.BuildXml("\"C:\\Tools\\WinMemCleaner.exe\"", @"PC\user");

        Assert.True(StartupTaskDefinition.TryGetCommand(xml, out var command));
        Assert.Equal(@"C:\Tools\WinMemCleaner.exe", command);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not xml at all")]
    [InlineData("<Task><Actions/></Task>")]
    [InlineData("<Task xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\"><Actions><Exec/></Actions></Task>")]
    public void TryGetCommand_BadOrUnrelatedXml_ReturnsFalse(string? xml)
    {
        Assert.False(StartupTaskDefinition.TryGetCommand(xml, out var command));
        Assert.Equal(string.Empty, command);
    }

    [Theory]
    [InlineData(@"C:\Tools\App.exe", @"c:\tools\app.EXE", true)]
    [InlineData(@"C:\Tools\..\Tools\App.exe", @"C:\Tools\App.exe", true)]
    [InlineData(@"C:\Tools\App.exe", @"D:\Tools\App.exe", false)]
    public void SamePath_IgnoresCaseAndNormalizes(string a, string b, bool expected)
    {
        Assert.Equal(expected, StartupTaskDefinition.SamePath(a, b));
    }

    [Fact]
    public void SamePath_InvalidPath_ReturnsFalse()
    {
        Assert.False(StartupTaskDefinition.SamePath("C:\\bad\0path.exe", @"C:\Tools\App.exe"));
    }

    private const string Exe = @"D:\新位置\WinMemCleaner.exe";
    private const string OldExe = @"C:\Old Folder\WinMemCleaner.exe";

    private static string XmlFor(string exe) => StartupTaskDefinition.BuildXml(exe, @"PC\user");

    [Fact]
    public void Decide_PathMatches_DoesNothing()
    {
        Assert.Equal(StartupReconcileAction.None, StartupTaskDefinition.Decide(true, true, XmlFor(Exe), Exe));
        Assert.Equal(StartupReconcileAction.None, StartupTaskDefinition.Decide(true, true, XmlFor(Exe.ToUpperInvariant()), Exe));
    }

    [Fact]
    public void Decide_PathDrifted_RecreatesTask()
    {
        Assert.Equal(StartupReconcileAction.CreateDrifted, StartupTaskDefinition.Decide(true, true, XmlFor(OldExe), Exe));
    }

    [Fact]
    public void Decide_TaskMissing_CreatesTask()
    {
        Assert.Equal(StartupReconcileAction.CreateMissing, StartupTaskDefinition.Decide(true, false, null, Exe));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not xml")]
    [InlineData("<Task xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\"/>")]
    public void Decide_UnreadableExistingTask_RecreatesTask(string xml)
    {
        Assert.Equal(StartupReconcileAction.CreateDrifted, StartupTaskDefinition.Decide(true, true, xml, Exe));
    }

    [Fact]
    public void Decide_SettingOff_RemovesOnlyExistingTask()
    {
        Assert.Equal(StartupReconcileAction.Remove, StartupTaskDefinition.Decide(false, true, XmlFor(Exe), Exe));
        Assert.Equal(StartupReconcileAction.None, StartupTaskDefinition.Decide(false, false, null, Exe));
    }

    [Fact]
    public void Decide_AfterRecreate_IsStable()
    {
        // Simulates move -> start -> reconcile -> restart: the second pass must be a no-op.
        var first = StartupTaskDefinition.Decide(true, true, XmlFor(OldExe), Exe);
        var second = StartupTaskDefinition.Decide(true, true, XmlFor(Exe), Exe);

        Assert.Equal(StartupReconcileAction.CreateDrifted, first);
        Assert.Equal(StartupReconcileAction.None, second);
    }

    [Fact]
    public void BuildXml_RejectsEmptyArguments()
    {
        Assert.Throws<ArgumentException>(() => StartupTaskDefinition.BuildXml(" ", @"PC\user"));
        Assert.Throws<ArgumentException>(() => StartupTaskDefinition.BuildXml(@"C:\a.exe", ""));
    }
}
