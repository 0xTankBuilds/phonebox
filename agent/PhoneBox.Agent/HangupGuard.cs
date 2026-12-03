using System.Runtime.InteropServices;

namespace PhoneBox.Agent;

/// <summary>#1030: a SIGHUP that doesn't come from a closed terminal must not stop the agent.</summary>
public static class HangupGuard
{
    public static IDisposable? Install(bool hasTerminal) => hasTerminal ? null
        : PosixSignalRegistration.Create(PosixSignal.SIGHUP, context => context.Cancel = true);

    /// <summary>Whether this process has a controlling terminal: opening /dev/tty fails (ENXIO) when it has none.</summary>
    internal static bool HasTerminal(string tty = "/dev/tty")
    {
        try
        {
            using var handle = File.OpenHandle(tty, FileMode.Open, FileAccess.Read);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }
}
