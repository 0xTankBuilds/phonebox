using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace PhoneBox.Agent;

public sealed partial class QuotaMonitor
{
    internal Func<string?> VibeKeySource { get; init; } = VibeQuota.ResolveKey;

    private volatile QuotaProvider? _vibe;
    private long _vibeNextAt;
    private int _vibeFailures;
    private int _vibeOffline;
    private string? _vibeRefused;
    private long _vibeRefusedAt;

    internal const long VibeHealthyMs = 180_000;
    private const long VibeKeyRecheckMs = 60_000;
    private const long VibeRefusedRetryMs = 1_800_000;
    private const long VibeOfflineRetryMs = 30_000;
    internal const int VibeOfflineRetries = 3;
    private const long VibeUnrecognizedMs = 900_000;
    private const long VibeMaxWaitMs = 3_605_000;
    private const string VibeName = "Mistral Vibe";
    private const string VibePlan = "Mistral Vibe";
    private const string VibeRefusedMessage = "Not a Vibe plan key";

    private enum VibeResult { Ok, Limited, Refused, Offline, Unrecognized, Failed }

    internal bool IsVibeEnabled() => config is null || config.Get().ShowVibeQuota();

    internal async Task VibeTickAsync(long nowMs, CancellationToken ct)
    {
        var started = Environment.TickCount64;
        if (!IsVibeEnabled())
        {
            _vibe = null;
            return;
        }
        if (_vibeNextAt - nowMs > VibeMaxWaitMs) _vibeNextAt = nowMs + VibeMaxWaitMs;
        if (nowMs < _vibeNextAt) return;

        var key = VibeKeySource();
        if (key is null)
        {
            _vibe = null;
            _vibeNextAt = nowMs + VibeKeyRecheckMs;
            return;
        }

        var print = Fingerprint(key);
        if (print == _vibeRefused && nowMs - _vibeRefusedAt is >= 0 and < VibeRefusedRetryMs)
        {
            _vibe = KeepVibe(VibeRefusedMessage);
            _vibeNextAt = nowMs + VibeKeyRecheckMs;
            return;
        }

        var (result, retryAfter) = await FetchVibe(key, nowMs, ct);
        var answeredMs = nowMs + Math.Max(0, Environment.TickCount64 - started);
        long next;
        switch (result)
        {
            case VibeResult.Ok:
                _vibeFailures = _vibeOffline = 0;
                next = nowMs + VibeHealthyMs;
                break;
            case VibeResult.Refused:
                _vibeRefused = print;
                _vibeRefusedAt = nowMs;
                next = nowMs + VibeRefusedRetryMs;
                break;
            case VibeResult.Offline when _vibeOffline <= VibeOfflineRetries:
                next = nowMs + VibeOfflineRetryMs;
                break;
            case VibeResult.Unrecognized:
                next = nowMs + VibeUnrecognizedMs;
                break;
            case VibeResult.Limited:
                next = answeredMs + (long)Math.Clamp((retryAfter ?? TimeSpan.FromMinutes(5)).TotalMilliseconds, 0, 3_600_000);
                _vibe = KeepVibe("Mistral Vibe is limiting quota checks; trying again at " + DateTimeOffset.FromUnixTimeMilliseconds(next).ToLocalTime().ToString("HH:mm"));
                break;
            default:
                if (result != VibeResult.Offline) _vibeOffline = 0;
                next = nowMs + VibeBackoffMs(++_vibeFailures);
                break;
        }
        _vibeNextAt = next;
    }

    private async Task<(VibeResult Result, TimeSpan? RetryAfter)> FetchVibe(string key, long nowMs, CancellationToken ct)
    {
        try
        {
            string? plan = null;
            bool? subscriptionPayg = null;

            try
            {
                using var subReq = new HttpRequestMessage(HttpMethod.Get, VibeQuota.SubscriptionUrl);
                subReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
                subReq.Headers.Accept.ParseAdd("application/json");

                using var subRes = await Http.SendAsync(subReq, ct);
                if (subRes.IsSuccessStatusCode)
                {
                    var subBody = await subRes.Content.ReadAsStringAsync(ct);
                    plan = VibeQuota.ParseSubscriptionPlan(subBody);
                    try
                    {
                        using var doc = JsonDocument.Parse(subBody);
                        if (doc.RootElement.ValueKind == JsonValueKind.Object)
                        {
                            if (doc.RootElement.TryGetProperty("vibe_payg_enabled", out var paygProp))
                                subscriptionPayg = paygProp.ValueKind == JsonValueKind.True;
                        }
                    }
                    catch (System.Text.Json.JsonException) { }
                }
                else if (subRes.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound or HttpStatusCode.PaymentRequired)
                {
                    _vibe = KeepVibe(VibeRefusedMessage);
                    return (VibeResult.Refused, null);
                }
            }
            catch (HttpRequestException) when (_vibeOffline <= VibeOfflineRetries)
            {
                _vibeOffline++;
                if (_vibe is not { UpdatedAt: not null })
                    _vibe = KeepVibe("Could not reach Mistral Vibe");
                return (VibeResult.Offline, null);
            }

            using var req = new HttpRequestMessage(HttpMethod.Get, VibeQuota.BudgetUrl);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
            req.Headers.Accept.ParseAdd("application/json");

            using var res = await Http.SendAsync(req, ct);
            _vibeOffline = 0;

            if (res.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable)
                return (VibeResult.Limited, RetryAfter(res.Headers.RetryAfter) ?? TimeSpan.FromMinutes(5));

            if (res.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.NotFound or HttpStatusCode.PaymentRequired)
            {
                _vibe = KeepVibe(VibeRefusedMessage);
                return (VibeResult.Refused, null);
            }

            if (!res.IsSuccessStatusCode)
            {
                log.LogDebug("vibe quota: HTTP {Status}", (int)res.StatusCode);
                _vibe = KeepVibe("Could not fetch quota (HTTP " + (int)res.StatusCode + ")");
                return (VibeResult.Failed, null);
            }

            var body = await res.Content.ReadAsStringAsync(ct);
            var reading = VibeQuota.ParseBudget(body, plan, subscriptionPayg);
            if (reading is null)
            {
                log.LogDebug("vibe quota: unrecognized reply ({Length} bytes)", body.Length);
                _vibe = KeepVibe("Mistral Vibe sent a quota reply this version does not recognize");
                return (VibeResult.Unrecognized, null);
            }

            var finalPlan = reading.Value.Plan ?? plan ?? VibePlan;
            var extra = reading.Value.Payg ? "Pay-as-you-go" : null;
            _vibe = new QuotaProvider("vibe", VibeName, finalPlan, reading.Value.Limits, extra, nowMs, null);
            return (VibeResult.Ok, null);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (HttpRequestException ex) when (ex.HttpRequestError is HttpRequestError.ConnectionError or HttpRequestError.NameResolutionError)
        {
            log.LogDebug("vibe quota: {Msg}", ex.Message);
            if (++_vibeOffline > VibeOfflineRetries || _vibe is not { UpdatedAt: not null })
                _vibe = KeepVibe("Could not reach Mistral Vibe: " + ex.Message);
            return (VibeResult.Offline, null);
        }
        catch (Exception ex)
        {
            log.LogDebug("vibe quota: {Msg}", ex.Message);
            _vibe = KeepVibe("Could not fetch quota: " + ex.Message);
            return (VibeResult.Failed, null);
        }
    }

    private static long VibeBackoffMs(int failures) =>
        (long)TimeSpan.FromMinutes(Math.Min(15, Math.Pow(2, Math.Clamp(failures, 1, 10) - 1))).TotalMilliseconds;

    private QuotaProvider KeepVibe(string error) =>
        _vibe is { UpdatedAt: not null } prev ? prev with { Error = error }
            : new QuotaProvider("vibe", VibeName, VibePlan, [], null, null, error);

    internal QuotaProvider? GetVibeForTest() => _vibe;
}
