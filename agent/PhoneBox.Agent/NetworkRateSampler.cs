using System.Diagnostics;

namespace PhoneBox.Agent;

/// <summary>
/// The network rate from two readings of the adapters' byte counters, one reading per tick of <see cref="SystemMonitor"/>.
/// A reading can fail for a moment while an adapter goes away or comes back: on macOS the interface list threw
/// NetworkInformationException when Wi-Fi dropped, and as an unhandled exception in the sampling loop it stopped the
/// whole agent (#1008). A failed reading is skipped instead: the rate keeps its last value, the next reading that works
/// is compared with the last one that did, and the failure is logged once, with its type, until a reading works again.
/// </summary>
internal sealed class NetworkRateSampler(Func<IReadOnlyList<string>, Dictionary<string, (long Rx, long Tx)>> read, ILogger log)
{
    private Dictionary<string, (long Rx, long Tx)>? _before;
    private long _beforeAt;
    private bool _failing;

    /// <summary>Bytes per second down and up, as of the last two readings that worked; 0 until there are two.</summary>
    public (double Down, double Up) Rate { get; private set; }

    /// <summary>Takes a reading of the <paramref name="chosen"/> adapters at <paramref name="timestamp"/> (Stopwatch ticks).</summary>
    public (double Down, double Up) Sample(IReadOnlyList<string> chosen, long timestamp)
    {
        Dictionary<string, (long Rx, long Tx)> now;
        // any failure: this one reading must never stop the agent, and the log line names the exception's type
        try { now = read(chosen); }
        catch (Exception ex)
        {
            if (!_failing)
                log.LogWarning("network counters could not be read ({Type}: {Message}); the rate keeps its last value and they are read again each second",
                    ex.GetType().Name, ex.Message);
            _failing = true;
            return Rate;
        }
        if (_failing) log.LogInformation("network counters can be read again");
        _failing = false;
        if (_before is not null)
            Rate = SystemMonitor.NetworkRates(_before, now, Math.Max(0.001, (timestamp - _beforeAt) / (double)Stopwatch.Frequency));
        (_before, _beforeAt) = (now, timestamp);
        return Rate;
    }
}
