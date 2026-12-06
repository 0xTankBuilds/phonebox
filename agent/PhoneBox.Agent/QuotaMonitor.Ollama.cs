using System.Net;
using System.Net.Http.Headers;

namespace PhoneBox.Agent;

public sealed partial class QuotaMonitor
{
    /// <summary>
    /// Where the Ollama API key comes from: the key saved in Settings, else OLLAMA_API_KEY. Tests give a key of their own
    /// instead of the settings and the environment.
    /// </summary>
    internal Func<string?> OllamaKeySource { get; init; } = () => OllamaQuota.PickKey(config?.Get().Ollama.ApiKey, OllamaQuota.ReadKey);

    private volatile QuotaProvider? _ollama;
    private long _ollamaNextAt;
    private int _ollamaFailures;
    private int _ollamaOffline;
    private string? _ollamaRefused;
    private long _ollamaRefusedAt;

    /// <summary>Grok's interval. Ollama allows 10 requests a minute per user, shared with every key and device.</summary>
    internal const long OllamaHealthyMs = 180_000;
    private const long OllamaKeyRecheckMs = 60_000;
    private const long OllamaRefusedRetryMs = 1_800_000;
    private const long OllamaOfflineRetryMs = 30_000;
    internal const int OllamaOfflineRetries = 3;
    private const long OllamaUnrecognizedMs = 900_000;
    private const long OllamaMaxWaitMs = 3_605_000;
    private const string OllamaName = "Ollama";
    private const string OllamaPlan = "Ollama Cloud";
    private const string OllamaRefusedMessage = "Ollama did not accept the API key";
    internal const string OllamaNoKeyMessage = "Add an Ollama API key in Settings › AI quotas & CodexBar, or set OLLAMA_API_KEY";

    private enum OllamaResult { Ok, Limited, Refused, Offline, Unrecognized, Failed }

    /// <summary>Ollama is polled only while an enabled page shows Ollama quotas. Unit tests without a config poll it.</summary>
    internal bool IsOllamaEnabled() => config is null || config.Get().ShowOllamaQuota();

    /// <summary>
    /// One pass of the usage loop for Ollama. The key is sent to ollama.com and nowhere else, and it is not written
    /// into the quota snapshot or the log.
    /// </summary>
    internal async Task OllamaTickAsync(long nowMs, CancellationToken ct)
    {
        var started = Environment.TickCount64;
        // Only while an enabled page shows Ollama quotas: otherwise the key is not read and nothing is sent.
        if (!IsOllamaEnabled())
        {
            _ollama = null;
            return;
        }
        // A clock set back would otherwise hold the next check for as long as it moved.
        if (_ollamaNextAt - nowMs > OllamaMaxWaitMs) _ollamaNextAt = nowMs + OllamaMaxWaitMs;
        if (nowMs < _ollamaNextAt) return;

        var key = OllamaKeySource();
        if (key is null)
        {
            _ollama = KeepOllama(OllamaNoKeyMessage);
            _ollamaNextAt = nowMs + OllamaKeyRecheckMs;
            return;
        }

        var print = Fingerprint(key);
        if (print == _ollamaRefused && nowMs - _ollamaRefusedAt is >= 0 and < OllamaRefusedRetryMs)
        {
            _ollama = KeepOllama(OllamaRefusedMessage);
            _ollamaNextAt = nowMs + OllamaKeyRecheckMs;
            return;
        }

        var (result, retryAfter) = await FetchOllama(key, nowMs, ct);
        // Retry-After counts from the answer, not from when the request left.
        var answeredMs = nowMs + Math.Max(0, Environment.TickCount64 - started);
        long next;
        switch (result)
        {
            case OllamaResult.Ok:
                _ollamaFailures = _ollamaOffline = 0;
                next = nowMs + OllamaHealthyMs;
                break;
            case OllamaResult.Refused:
                _ollamaRefused = print;
                _ollamaRefusedAt = nowMs;
                next = nowMs + OllamaKeyRecheckMs;
                break;
            case OllamaResult.Offline when _ollamaOffline <= OllamaOfflineRetries:
                next = nowMs + OllamaOfflineRetryMs;
                break;
            case OllamaResult.Unrecognized:
                next = nowMs + OllamaUnrecognizedMs;
                break;
            case OllamaResult.Limited:
                next = answeredMs + (long)Math.Clamp((retryAfter ?? TimeSpan.FromMinutes(5)).TotalMilliseconds, 0, 3_600_000);
                _ollama = KeepOllama($"Ollama is limiting quota checks; trying again at {DateTimeOffset.FromUnixTimeMilliseconds(next).ToLocalTime():HH:mm}");
                break;
            default:
                if (result != OllamaResult.Offline) _ollamaOffline = 0;
                next = nowMs + OllamaBackoffMs(++_ollamaFailures);
                break;
        }
        _ollamaNextAt = next;
    }

    private async Task<(OllamaResult Result, TimeSpan? RetryAfter)> FetchOllama(string key, long nowMs, CancellationToken ct)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, OllamaQuota.BalanceUrl);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
            req.Headers.Accept.ParseAdd("application/json");
            using var res = await Http.SendAsync(req, ct);
            _ollamaOffline = 0;
            if (res.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable)
                return (OllamaResult.Limited, RetryAfter(res.Headers.RetryAfter) ?? TimeSpan.FromMinutes(5));
            if (res.StatusCode == HttpStatusCode.Unauthorized)
            {
                _ollama = KeepOllama(OllamaRefusedMessage);
                return (OllamaResult.Refused, null);
            }
            if (!res.IsSuccessStatusCode)
            {
                log.LogDebug("ollama quota: HTTP {Status}", (int)res.StatusCode);
                // 403 is a suspended account in Ollama's docs: say so rather than a bare status code.
                _ollama = KeepOllama(res.StatusCode == HttpStatusCode.Forbidden
                    ? "Ollama refused the request: the account may be suspended (HTTP 403)"
                    : $"Could not fetch quota (HTTP {(int)res.StatusCode})");
                return (OllamaResult.Failed, null);
            }
            var body = await res.Content.ReadAsStringAsync(ct);
            if (OllamaQuota.Parse(body, nowMs) is not { } reading)
            {
                log.LogDebug("ollama quota: unrecognized reply ({Length} bytes)", body.Length);
                _ollama = KeepOllama("Ollama sent a quota reply this version doesn't recognize");
                return (OllamaResult.Unrecognized, null);
            }
            _ollama = new QuotaProvider("ollama", OllamaName, reading.Plan ?? OllamaPlan, reading.Limits, reading.Extra, nowMs, null);
            return (OllamaResult.Ok, null);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (HttpRequestException ex) when (ex.HttpRequestError is HttpRequestError.ConnectionError or HttpRequestError.NameResolutionError)
        {
            log.LogDebug("ollama quota: {Msg}", ex.Message);
            if (++_ollamaOffline > OllamaOfflineRetries || _ollama is not { UpdatedAt: not null })
                _ollama = KeepOllama("Could not reach Ollama: " + ex.Message);
            return (OllamaResult.Offline, null);
        }
        catch (Exception ex)
        {
            log.LogDebug("ollama quota: {Msg}", ex.Message);
            _ollama = KeepOllama("Could not fetch quota: " + ex.Message);
            return (OllamaResult.Failed, null);
        }
    }

    private static long OllamaBackoffMs(int failures) =>
        (long)TimeSpan.FromMinutes(Math.Min(15, Math.Pow(2, Math.Clamp(failures, 1, 10) - 1))).TotalMilliseconds;

    /// <summary>
    /// The last good reading stays on the card with the error beside it, a purchased balance without limits too (only a
    /// good reading has <see cref="QuotaProvider.UpdatedAt"/>); with none, a card with only the error.
    /// </summary>
    private QuotaProvider KeepOllama(string error) =>
        _ollama is { UpdatedAt: not null } prev ? prev with { Error = error }
            : new QuotaProvider("ollama", OllamaName, OllamaPlan, [], null, null, error);
}
