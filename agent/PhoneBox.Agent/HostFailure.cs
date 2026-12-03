namespace PhoneBox.Agent;

/// <summary>
/// #1008: a background service that throws stops the host (BackgroundServiceExceptionBehavior.StopHost, the default),
/// and the agent then exited with 0. launchd (KeepAlive SuccessfulExit=false) and systemd (Restart=on-failure) take a
/// clean exit for a deliberate stop, so the agent stayed down; and the host's own log line names neither the service
/// nor where it threw. This notes the failed services, names them in the log, and the agent exits with
/// <see cref="ExitCode"/>.
/// </summary>
/// <remarks>
/// The services are looked at in <see cref="StoppingAsync"/>, which the host calls once it has begun stopping but before
/// it stops any service: a service that has failed by then is what stopped the host, or failed before anyone asked it
/// to stop. A service that fails only while a requested stop (Quit, a restart, an update) cancels it does not count, so
/// quitting never turns into a restart. (An ApplicationStopping callback could not tell them apart: the host may already
/// be stopping the services while it runs.)
/// </remarks>
public sealed class HostFailure(Func<IEnumerable<IHostedService>> services, ILogger<HostFailure> log) : IHostedLifecycleService
{
    /// <summary>Exit code after a background service failed (EX_SOFTWARE): not 0, so the service manager starts the agent again.</summary>
    public const int ExitCode = 70;

    /// <summary>A background service that had failed when the host began stopping, by its type name.</summary>
    public sealed record Failure(string Service, Exception Error);

    private volatile IReadOnlyList<Failure> _failures = [];

    /// <summary>The background services that had failed when the host began stopping; empty while it runs.</summary>
    public IReadOnlyList<Failure> Failures => _failures;

    public Task StoppingAsync(CancellationToken cancellationToken)
    {
        var found = Failed(services());
        foreach (var f in found) log.LogCritical(f.Error, "{Service} failed and stopped the agent", f.Service);
        _failures = found;
        return Task.CompletedTask;
    }

    public Task StartingAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    public Task StartedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    public Task StoppedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    internal static IReadOnlyList<Failure> Failed(IEnumerable<IHostedService> services) =>
        [.. services.OfType<BackgroundService>()
            .Select(s => new { Service = s, Error = ErrorOf(s.ExecuteTask) })
            .Where(x => x.Error is not null)
            .Select(x => new Failure(x.Service.GetType().Name, x.Error!))];

    /// <summary>
    /// Why a service's task ended before the host began stopping: its exception, or, for a task that ended canceled
    /// (an OperationCanceledException of its own, the stop token not being cancelled yet), the cancellation itself.
    /// The host treats both as a failure and stops for them.
    /// </summary>
    private static Exception? ErrorOf(Task? task) => task switch
    {
        { IsFaulted: true, Exception: { } e } => e.InnerExceptions.Count == 1 ? e.InnerException! : e,
        { IsCanceled: true } => new TaskCanceledException(task),
        _ => null,
    };

    /// <summary>
    /// The process's exit code once the host has stopped: a restart requested under launchd or systemd first
    /// (<see cref="AppRestart.ServiceRestartCode"/>), then a failed background service, else 0.
    /// </summary>
    internal static int ExitCodeFor(bool restartUnderServiceManager, bool backgroundServiceFailed) =>
        restartUnderServiceManager ? AppRestart.ServiceRestartCode
        : backgroundServiceFailed ? ExitCode
        : 0;
}
