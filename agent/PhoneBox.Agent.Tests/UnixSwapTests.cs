using PhoneBox.Agent;
using Xunit;

/// <summary>The swap figure comes from /proc/meminfo on Linux and from sysctl vm.swapusage on macOS; a machine without
/// swap gives (0, 0), and the panel then shows no swap rather than 0 of 0.</summary>
public sealed class UnixSwapTests
{
    [Fact]
    public void LinuxSwapIsTotalMinusFree()
    {
        var (used, total) = UnixSystem.ParseLinuxSwap("MemTotal:       16000000 kB\nSwapCached:            0 kB\nSwapTotal:       4194304 kB\nSwapFree:        3145728 kB\n");
        Assert.Equal(4194304d * 1024, total);
        Assert.Equal(1048576d * 1024, used);
    }

    [Theory]
    [InlineData("MemTotal: 1 kB\nSwapTotal:       0 kB\nSwapFree:        0 kB\n")]
    [InlineData("MemTotal: 1 kB\n")]
    [InlineData("")]
    [InlineData(null)]
    public void NoLinuxSwapGivesZero(string? meminfo) => Assert.Equal((0d, 0d), UnixSystem.ParseLinuxSwap(meminfo));

    [Fact]
    public void MacSwapReadsTheSysctlLine()
    {
        var (used, total) = UnixSystem.ParseMacSwap("total = 2048.00M  used = 1024.50M  free = 1023.50M  (encrypted)");
        Assert.Equal(2048d * 1024 * 1024, total);
        Assert.Equal(1024.5 * 1024 * 1024, used);
    }

    [Fact]
    public void MacWithoutSwapGivesZero() => Assert.Equal((0d, 0d), UnixSystem.ParseMacSwap("total = 0.00M  used = 0.00M  free = 0.00M  (encrypted)"));

    [Fact]
    public void ASmallSwapIsStillSwap()
    {
        const double Mib = 1024d * 1024;
        // 32 MiB is 0.03 GB: rounded to 0.1 GB it read as 0, and the panel showed "No swap"
        var (used, total) = SystemMonitor.SwapGb(8 * Mib, 32 * Mib);
        Assert.Equal(0.03, total);
        Assert.Equal(0.01, used);
        // anything below 0.01 GB keeps the smallest total that still shows a bar
        Assert.Equal(0.01, SystemMonitor.SwapGb(0, 1 * Mib).Total);
    }

    [Fact]
    public void HalfAGigabyteMovesInFinerSteps()
    {
        const double Gb = 1024d * 1024 * 1024;
        // 0.5 GB with 0.12 GB used: 0.1 GB steps made that 0.1 of 0.5 (20 % steps)
        var (used, total) = SystemMonitor.SwapGb(0.12 * Gb, 0.5 * Gb);
        Assert.Equal(0.5, total);
        Assert.Equal(0.12, used);
    }

    [Fact]
    public void NoSwapIsNothing() => Assert.Equal(((double?)null, (double?)null), SystemMonitor.SwapGb(0, 0));
}
