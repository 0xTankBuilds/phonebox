using System.Diagnostics;
using System.Net.NetworkInformation;
using PhoneBox.Agent;
using Xunit;

/// <summary>
/// #1008: on macOS the interface list threw NetworkInformationException while Wi-Fi dropped, and the system monitor's
/// loop let it through, which stopped the whole agent. A reading that fails is skipped and tried again on the next tick.
/// </summary>
public sealed class NetworkRateSamplerTests
{
    private static readonly IReadOnlyList<string> Auto = [];
    private static long Seconds(double s) => (long)(s * Stopwatch.Frequency);

    /// <summary>A reader that answers from a script: a counter value, or null to throw as macOS did.</summary>
    private static Func<IReadOnlyList<string>, Dictionary<string, (long Rx, long Tx)>> Script(params long?[] received)
    {
        var next = 0;
        return _ => received[next++] is { } rx
            ? new() { ["en0"] = (rx, rx / 2) }
            : throw new NetworkInformationException();
    }

    [Fact]
    public void AFailedReadingIsSkippedAndTheNextOneContinues()
    {
        var log = new ListLogger<SystemMonitor>();
        var sampler = new NetworkRateSampler(Script(1_000, 3_000, null, null, 9_000, 10_000), log);

        sampler.Sample(Auto, Seconds(0));
        Assert.Equal((2_000d, 1_000d), sampler.Sample(Auto, Seconds(1)));

        // Wi-Fi drops: no exception reaches the loop, and the rate keeps its last value
        Assert.Equal((2_000d, 1_000d), sampler.Sample(Auto, Seconds(2)));
        Assert.Equal((2_000d, 1_000d), sampler.Sample(Auto, Seconds(3)));

        // readable again: compared with the last reading that worked, over the whole gap
        Assert.Equal((2_000d, 1_000d), sampler.Sample(Auto, Seconds(4)));
        Assert.Equal((1_000d, 500d), sampler.Sample(Auto, Seconds(5)));

        // logged once per failure streak, with the exception's type, and once when it ends
        Assert.Equal(2, log.Lines.Count);
        Assert.Contains("NetworkInformationException", log.Lines[0]);
        Assert.Contains("can be read again", log.Lines[1]);
    }

    [Fact]
    public void AFailedFirstReadingLeavesTheRateAtZeroUntilTwoReadingsWork()
    {
        var sampler = new NetworkRateSampler(Script(null, 5_000, 6_000), new ListLogger<SystemMonitor>());
        Assert.Equal((0d, 0d), sampler.Sample(Auto, Seconds(0)));
        Assert.Equal((0d, 0d), sampler.Sample(Auto, Seconds(1)));
        Assert.Equal((1_000d, 500d), sampler.Sample(Auto, Seconds(2)));
    }

    [Fact]
    public void ANewFailureStreakIsLoggedAgain()
    {
        var log = new ListLogger<SystemMonitor>();
        var sampler = new NetworkRateSampler(Script(null, 1_000, null, 2_000), log);
        for (var i = 0; i < 4; i++) sampler.Sample(Auto, Seconds(i));
        Assert.Equal(2, log.Lines.Count(l => l.Contains("could not be read")));
    }
}
