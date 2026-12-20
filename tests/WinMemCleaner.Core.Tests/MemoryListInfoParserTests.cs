using WinMemCleaner.Core.Native;

namespace WinMemCleaner.Core.Tests;

public class MemoryListInfoParserTests
{
    private static ulong[] Fields()
    {
        var f = new ulong[MemoryListInfoParser.FieldCount];
        f[0] = 10; // zero
        f[1] = 20; // free
        f[2] = 30; // modified
        for (var i = 0; i < 8; i++)
        {
            f[5 + i] = (ulong)(i + 1); // standby priority 0..7 = 1..8
        }

        f[13] = 999; // repurposed counters must not be counted as standby
        return f;
    }

    [Fact]
    public void Parse_ConvertsPagesToBytes()
    {
        var info = MemoryListInfoParser.Parse(Fields(), pageSize: 4096);

        Assert.Equal(10 * 4096, info.ZeroBytes);
        Assert.Equal(20 * 4096, info.FreeBytes);
        Assert.Equal(30 * 4096, info.ModifiedBytes);
        Assert.Equal(8, info.StandbyBytesByPriority.Count);
        Assert.Equal(1 * 4096, info.StandbyBytesByPriority[0]);
        Assert.Equal(8 * 4096, info.StandbyBytesByPriority[7]);
    }

    [Fact]
    public void StandbyBytes_IsSumOfPriorities_AndMatchesStandbyPages()
    {
        var fields = Fields();

        var info = MemoryListInfoParser.Parse(fields, 4096);

        Assert.Equal(36 * 4096, info.StandbyBytes);
        Assert.Equal(36, MemoryListInfoParser.StandbyPages(fields));
    }

    [Fact]
    public void TooFewFields_Throws()
    {
        Assert.Throws<ArgumentException>(() => MemoryListInfoParser.Parse(new ulong[5], 4096));
        Assert.Throws<ArgumentException>(() => MemoryListInfoParser.StandbyPages(new ulong[5]));
    }
}
