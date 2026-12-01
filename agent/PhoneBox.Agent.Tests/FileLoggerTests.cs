using Microsoft.Extensions.Logging;
using PhoneBox.Agent;
using Xunit;

public sealed class FileLoggerTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"phonebox-logger-{Guid.NewGuid():N}.log");

    public void Dispose() => File.Delete(_path);

    [Fact]
    public void LoggingAfterDisposalDoesNotThrowOrAppend()
    {
        using var provider = new FileLoggerProvider(_path);
        var logger = provider.CreateLogger("PhoneBox.Fixture");
        logger.LogInformation("before shutdown");
        provider.Dispose();
        provider.Dispose();
        logger.LogInformation("after shutdown");

        var text = File.ReadAllText(_path);
        Assert.Contains("before shutdown", text);
        Assert.DoesNotContain("after shutdown", text);
    }

    private static Exception Thrown()
    {
        try { throw new System.Net.NetworkInformation.NetworkInformationException(); }
        catch (Exception ex) { return ex; }
    }

    /// <summary>#1008: the host's "BackgroundService failed" line had only the message, no type, stack trace or service.</summary>
    [Fact]
    public void AnErrorCarriesTheExceptionsTypeAndStackTraceOnce()
    {
        var thrown = Thrown();
        using (var provider = new FileLoggerProvider(_path))
        {
            var host = provider.CreateLogger("Microsoft.Extensions.Hosting.Internal.Host");
            host.LogError(thrown, "BackgroundService failed");
            host.LogCritical(thrown, "the IHost instance is stopping");
            // another one from the same place (a request that fails each time): no second trace either
            host.LogError(Thrown(), "again");
            provider.CreateLogger("PhoneBox.Agent.Fixture").LogWarning(new IOException("gone"), "a warning");
        }

        var text = File.ReadAllText(_path);
        Assert.Contains("BackgroundService failed | System.Net.NetworkInformation.NetworkInformationException", text);
        Assert.Single(text.Split('\n'), l => l.Contains(nameof(Thrown))); // the stack trace, once
        Assert.Contains("stopping | NetworkInformationException: ", text);
        Assert.Contains("again | NetworkInformationException: ", text);
        // below Error: the type and message, never a trace
        Assert.EndsWith("a warning | IOException: gone", text.TrimEnd());
    }

    [Fact]
    public async Task DisposingWhileALogIsBeingFormattedDoesNotFailTheCaller()
    {
        using var provider = new FileLoggerProvider(_path);
        var logger = provider.CreateLogger("PhoneBox.Fixture");
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pending = Task.Run(() => logger.Log(LogLevel.Information, default, "late", null, (message, _) =>
        {
            entered.TrySetResult();
            release.Task.WaitAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
            return message;
        }));
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            provider.Dispose();
        }
        finally { release.TrySetResult(); }

        await pending.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Empty(File.ReadAllText(_path));
    }
}
