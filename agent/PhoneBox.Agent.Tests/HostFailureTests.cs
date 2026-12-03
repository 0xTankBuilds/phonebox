using System.Net.NetworkInformation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PhoneBox.Agent;
using Xunit;

/// <summary>
/// #1008: a background service that threw stopped the host and the agent exited with 0, so launchd
/// (KeepAlive SuccessfulExit=false) and systemd (Restart=on-failure) did not start it again.
/// </summary>
public sealed class HostFailureTests
{
    private sealed class Throws : BackgroundService
    {
        protected override async Task ExecuteAsync(CancellationToken ct)
        {
            await Task.Yield();
            throw new NetworkInformationException();
        }
    }

    private sealed class Waits : BackgroundService
    {
        protected override Task ExecuteAsync(CancellationToken ct) => Task.Delay(Timeout.Infinite, ct);
    }

    /// <summary>Lets an OperationCanceledException of its own out while the host runs (a timeout, say): its task ends
    /// canceled, not faulted, and the host still stops for it.</summary>
    private sealed class CancelsItself : BackgroundService
    {
        protected override async Task ExecuteAsync(CancellationToken ct)
        {
            await Task.Yield();
            using var own = new CancellationTokenSource();
            own.Cancel();
            own.Token.ThrowIfCancellationRequested();
        }
    }

    /// <summary>Fails only once a requested stop cancels it, as a service with a careless shutdown path might.</summary>
    private sealed class ThrowsWhenStopped : BackgroundService
    {
        protected override async Task ExecuteAsync(CancellationToken ct)
        {
            try { await Task.Delay(Timeout.Infinite, ct); }
            catch (OperationCanceledException) { throw new InvalidOperationException("late"); }
        }
    }

    private static (IHost Host, HostFailure Failure, ListLogger<HostFailure> Log) Build(Action<IServiceCollection> services)
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        services(builder.Services);
        var log = new ListLogger<HostFailure>();
        // as Program.cs registers it
        builder.Services.AddSingleton(sp => new HostFailure(() => sp.GetServices<IHostedService>(), log));
        builder.Services.AddHostedService(sp => sp.GetRequiredService<HostFailure>());
        var host = builder.Build();
        return (host, host.Services.GetRequiredService<HostFailure>(), log);
    }

    private static async Task RunAsync(IHost host, HostFailure failure)
    {
        // the agent copes either way should a later .NET pass the failure on from Run (Program.cs)
        // only the host's own exception is let through: a host that doesn't stop in time still fails the test
        var run = host.RunAsync();
        await Task.WhenAny(run, Task.Delay(TimeSpan.FromSeconds(30)));
        Assert.True(run.IsCompleted, "the host did not stop within 30 s");
        try { await run; }
        catch (Exception) when (failure.Failures.Count > 0) { }
    }

    [Fact]
    public async Task AServiceThatThrowsStopsTheHostAndIsNamed()
    {
        var (host, failure, log) = Build(s => { s.AddHostedService<Waits>(); s.AddHostedService<Throws>(); });
        using (host) await RunAsync(host, failure);

        var failed = Assert.Single(failure.Failures);
        Assert.Equal(nameof(Throws), failed.Service);
        Assert.IsType<NetworkInformationException>(failed.Error);
        Assert.Contains(log.Lines, l => l.Contains("Throws failed and stopped the agent"));
        Assert.Equal(HostFailure.ExitCode, HostFailure.ExitCodeFor(restartUnderServiceManager: false, backgroundServiceFailed: failure.Failures.Count > 0));
    }

    [Fact]
    public async Task AServiceThatEndsCanceledOnItsOwnIsAFailureToo()
    {
        var (host, failure, log) = Build(s => { s.AddHostedService<Waits>(); s.AddHostedService<CancelsItself>(); });
        using (host) await RunAsync(host, failure);

        var failed = Assert.Single(failure.Failures);
        Assert.Equal(nameof(CancelsItself), failed.Service);
        Assert.IsAssignableFrom<OperationCanceledException>(failed.Error);
        Assert.Contains(log.Lines, l => l.Contains("CancelsItself failed and stopped the agent"));
    }

    [Fact]
    public async Task AQuitIsNotAFailureEvenWhenAServiceThrowsWhileStopping()
    {
        // repeated: which of the host's stop steps runs first used to be a race
        for (var i = 0; i < 20; i++)
        {
            var (host, failure, log) = Build(s => { s.AddHostedService<Waits>(); s.AddHostedService<ThrowsWhenStopped>(); });
            using (host)
            {
                // as Quit in the menu bar or the tray does, once the agent is running
                await host.StartAsync();
                host.Services.GetRequiredService<IHostApplicationLifetime>().StopApplication();
                await host.WaitForShutdownAsync().WaitAsync(TimeSpan.FromSeconds(30));
            }

            Assert.Empty(failure.Failures);
            Assert.Empty(log.Lines);
            Assert.Equal(0, HostFailure.ExitCodeFor(restartUnderServiceManager: false, backgroundServiceFailed: failure.Failures.Count > 0));
        }
    }

    [Fact]
    public void TheExitCodeTellsTheServiceManagerToStartTheAgentAgain()
    {
        Assert.Equal(0, HostFailure.ExitCodeFor(false, false));
        Assert.Equal(HostFailure.ExitCode, HostFailure.ExitCodeFor(false, true));
        Assert.NotEqual(0, HostFailure.ExitCode);
        Assert.NotEqual(AppRestart.ServiceRestartCode, HostFailure.ExitCode);
        // a requested restart under launchd or systemd keeps its own code
        Assert.Equal(AppRestart.ServiceRestartCode, HostFailure.ExitCodeFor(true, false));
        Assert.Equal(AppRestart.ServiceRestartCode, HostFailure.ExitCodeFor(true, true));
    }
}
