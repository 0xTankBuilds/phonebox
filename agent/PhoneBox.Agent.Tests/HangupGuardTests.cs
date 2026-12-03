using System.Diagnostics;
using System.Runtime.InteropServices;
using PhoneBox.Agent;
using Xunit;

/// <summary>
/// #1030: under launchd a tree kill (Process.Kill(entireProcessTree: true) stops each process before it kills it) can
/// leave a stopped grandchild in the agent's orphaned process group, and the kernel then sends SIGHUP to the whole
/// group, the agent included.
/// </summary>
public class HangupGuardTests
{
    // Held here so the registration can't be collected: its finalizer would unregister the cancelling handler, and a
    // SIGHUP that arrives after that ends the whole test run.
    private static IDisposable? _guard;

    [Fact]
    public void WithoutATerminalAHangupDoesNotStopTheAgent()
    {
        if (OperatingSystem.IsWindows()) return; // no SIGHUP there

        // Not disposed: the guard stays for the rest of the run, so a SIGHUP that is still being dispatched when this
        // test ends never meets a process without it. Nothing else in the tests sends SIGHUP.
        _guard ??= HangupGuard.Install(hasTerminal: false);
        Assert.NotNull(_guard); // without it, the SIGHUP below would end the whole test run

        // A second handler only notes the signal (it doesn't cancel it), so the test knows the signal was dispatched
        using var delivered = new ManualResetEventSlim();
        using var observer = PosixSignalRegistration.Create(PosixSignal.SIGHUP, _ => delivered.Set());

        using var hangup = Process.Start("kill", ["-HUP", Environment.ProcessId.ToString()])!;
        hangup.WaitForExit();
        Assert.Equal(0, hangup.ExitCode);
        Assert.True(delivered.Wait(TimeSpan.FromSeconds(10)), "the SIGHUP never arrived");
    }

    [Fact]
    public void ClosingTheTerminalStillStopsAnAgentStartedFromIt()
    {
        using var guard = HangupGuard.Install(hasTerminal: true);
        Assert.Null(guard);
    }

    [Fact]
    public void AProcessThatCannotOpenItsTerminalHasNone()
    {
        // launchd, systemd and PhoneBox.app start the agent without a controlling terminal: opening /dev/tty fails
        var missing = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "tty");
        Assert.False(HangupGuard.HasTerminal(missing));
    }
}
