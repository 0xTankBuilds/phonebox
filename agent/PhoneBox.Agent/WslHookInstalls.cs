using System.Diagnostics;
using System.Text.Json;

namespace PhoneBox.Agent;

/// <summary>
/// A hook installed inside WSL distros as well as in the Windows profile (Cursor's ~/.cursor/hooks.json, Claude Code's
/// ~/.claude/settings.json). The files it went to are remembered in a small JSON list, so the distros are looked at
/// only with WSL watching on or after an install there, and Remove still finds those hooks once WSL watching is
/// turned off. A stopped distro is never started for it: its share is not opened, and its recorded hook stays until
/// Remove runs with the distro up.
/// </summary>
internal static class WslHookInstalls
{
    // \\wsl.localhost paths: Windows compares them without case
    internal static readonly StringComparer PathComparer = StringComparer.OrdinalIgnoreCase;

    // one Install or Remove at a time: the record is read, the files written and the record updated as one step
    private static readonly Lock Gate = new();

    /// <summary>
    /// Installs or removes a hook in the native profile (<paramref name="native"/>, which returns its first error) and
    /// in the distros: on install, with <paramref name="wsl"/> on, in the running distros whose home has
    /// <paramref name="folder"/>; on remove, in every distro it was installed in (also with <paramref name="wsl"/> off
    /// now), and with <paramref name="wsl"/> on in the other running distros too. <paramref name="inDistro"/> writes one
    /// distro's file, given the distro home that must stay readable for a missing file to count as removed, and calls
    /// the action it is given with each file it wrote (the backup and the file itself). Those files are then made
    /// owner-only again with <paramref name="restrict"/> (<see cref="RestrictInDistro"/> when not given), also when the
    /// write failed halfway: a file created through \\wsl.localhost comes out 0644, and settings.json can hold API keys.
    /// On Remove a recorded file is restricted whatever was written, and it leaves the record only once both the
    /// removal and the restriction worked, so a restriction that failed is tried again on the next Remove. Returns the
    /// first error, or null.
    /// </summary>
    internal static string? ConfigureAll(bool install, bool wsl, Func<IReadOnlyList<WslHomes.Entry>> running, string installsPath,
        string folder, string file, Func<string?> native, Func<string, string?, Action<string>, string?> inDistro,
        Func<IReadOnlyList<string>, string?>? restrict = null)
    {
        restrict ??= RestrictInDistro;
        lock (Gate)
        {
            // an unreadable record stops here, before any hook is written or the record replaced
            if (ReadRecord(installsPath, out var remembered) is { } recordError) return recordError;
            var (targets, stopped) = install && !wsl ? ([], []) : Targets(wsl, running, remembered, folder, file);
            // a remembered file whose tool folder was deleted since is not installed to again: that would make the folder
            // anew. It stays recorded, so Remove still looks there.
            if (install) targets = targets.Where(p => FolderExists(Path.GetDirectoryName(p))).ToList();
            string? error = null;
            if (install && targets.Count > 0)
            {
                // recorded before it is written, so no distro can get a hook that Remove does not know about; an entry
                // whose write then fails does no harm (the page offers Remove for it, and Remove tries it again); one
                // refused as a link leaves the record again below
                error = Record(installsPath, remembered, remembered.Concat(targets));
                if (error is not null) targets.Clear(); // not recorded: not written either
            }
            var recorded = install && error is null ? remembered.Concat(targets).Distinct(PathComparer).ToList() : remembered.ToList();
            var nativeError = native();
            error ??= nativeError;
            var done = new List<string>();
            var links = new List<string>();
            foreach (var path in targets)
            {
                // a distro's file counts as removed only while its home can be read: a share that does not answer may still have it
                var written = new List<string>();
                var e = inDistro(path, Path.GetDirectoryName(Path.GetDirectoryName(path)), written.Add);
                var retry = !install && remembered.Contains(path, PathComparer);
                var bak = path + ".phonebox.bak";
                // never a link: chmod would change the file it points to (a dotfiles copy), which PhoneBox did not write
                var toRestrict = new[] { path, bak }
                    .Where(f => (retry || written.Contains(f, PathComparer)) && File.Exists(f) && !IsLink(f)).ToList();
                var re = toRestrict.Count > 0 ? restrict(toRestrict) : null;
                if (e is not null) error ??= $"{path}: {e}";
                if (re is not null) error ??= $"{path}: {re}";
                // a file still to be made owner-only stays recorded, so the next Remove tries again
                if (e is null && re is null) done.Add(path);
                // a new entry that is a link was refused before anything was written (a stow or home-manager setup): it
                // holds no hook of PhoneBox's, so it leaves the record again; kept, it would count as installed for good
                else if (install && e is not null && written.Count == 0 && !remembered.Contains(path, PathComparer) && IsLink(path))
                    links.Add(path);
            }
            if (links.Count > 0)
            {
                var le = Record(installsPath, recorded, recorded.Where(p => !links.Contains(p, PathComparer)));
                error ??= le;
            }
            // a stopped distro is not started to remove the hook: it stays recorded, and Remove takes it off once the
            // distro runs
            if (!install && stopped.Count > 0) error ??= $"{stopped[0]}: not removed, its WSL distro is not running";
            if (!install)
            {
                // only the files the hook was removed from leave the record; one that failed is tried again next time
                var e = Record(installsPath, remembered, remembered.Where(p => !done.Contains(p, PathComparer)));
                error ??= e;
            }
            return error;
        }
    }

    /// <summary>
    /// The distros' files to look at, in running distros only (opening a stopped one's share would start it): with
    /// <paramref name="wsl"/> each one whose home has <paramref name="folder"/> (the tool has been used there), and
    /// always the ones the hook was installed to. Without either WSL is not asked at all. Stopped: the remembered files
    /// whose distro is not running.
    /// </summary>
    internal static (List<string> Running, List<string> Stopped) Targets(bool wsl, Func<IReadOnlyList<WslHomes.Entry>> running,
        IReadOnlyList<string> remembered, string folder, string file)
    {
        if (!wsl && remembered.Count == 0) return ([], []);
        var targets = new List<string>();
        var stopped = remembered.ToList();
        foreach (var home in running())
        {
            if (wsl)
            {
                var dir = Path.Combine(home.Home, folder);
                try { if (Directory.Exists(dir)) targets.Add(Path.Combine(dir, file)); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
            var root = home.Root.TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            foreach (var p in remembered.Where(p => p.StartsWith(root, StringComparison.OrdinalIgnoreCase)))
            {
                targets.Add(p);
                stopped.Remove(p);
            }
        }
        return (targets.Distinct(PathComparer).ToList(), stopped);
    }

    /// <summary>
    /// Whether a path that could not be read as a file is still there: a Linux symlink seen through \\wsl.localhost
    /// reports that it exists (a reparse point) while reading it fails as if it were missing. Writing then would put a
    /// file with only the hooks in place of the link, so the caller stops instead.
    /// </summary>
    internal static bool UnreadableEntry(string path)
    {
        try
        {
            if (File.Exists(path) || new FileInfo(path).LinkTarget is not null) return true;
            return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return false; }
    }

    /// <summary>Whether a path is a link (a Linux symlink through \\wsl.localhost shows as a reparse point).</summary>
    internal static bool IsLink(string path)
    {
        try { return new FileInfo(path).LinkTarget is not null || (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return false; }
    }

    /// <summary>The distro and the Linux path of a file under \\wsl.localhost\&lt;distro&gt; (or \\wsl$\&lt;distro&gt;); null for any other path.</summary>
    internal static (string Distro, string Path)? DistroPath(string path)
    {
        foreach (var prefix in new[] { @"\\wsl.localhost\", @"\\wsl$\" })
        {
            if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
            var rest = path[prefix.Length..];
            var slash = rest.IndexOf('\\');
            if (slash <= 0) return null;
            return (rest[..slash], "/" + rest[(slash + 1)..].Replace('\\', '/'));
        }
        return null;
    }

    /// <summary>
    /// Sets files written into a distro to 0600 again, with `wsl.exe -d &lt;distro&gt; --exec find &lt;paths&gt; -maxdepth 0
    /// -type f -exec chmod 600 -- {} +` (no shell; the distro is running). find without -L skips a path that became a
    /// symlink since, so chmod never reaches the file a link points to. Elsewhere, and for paths outside a distro,
    /// nothing to do. Returns an error, or null.
    /// </summary>
    internal static string? RestrictInDistro(IReadOnlyList<string> paths)
    {
        if (!OperatingSystem.IsWindows() || paths.Count == 0 || DistroPath(paths[0]) is not { } first) return null;
        var linux = paths.Select(DistroPath).ToList();
        if (linux.Any(p => p is null || !p.Value.Distro.Equals(first.Distro, StringComparison.OrdinalIgnoreCase))) return null;
        try
        {
            var psi = new ProcessStartInfo("wsl.exe") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
            foreach (var a in new[] { "-d", first.Distro, "--exec", "find" }) psi.ArgumentList.Add(a);
            foreach (var p in linux) psi.ArgumentList.Add(p!.Value.Path); // always absolute, so never read as an option
            foreach (var a in new[] { "-maxdepth", "0", "-type", "f", "-exec", "chmod", "600", "--", "{}", "+" }) psi.ArgumentList.Add(a);
            using var proc = Process.Start(psi);
            if (proc is null) return "its mode could not be set to 600 (wsl.exe did not start)";
            var err = proc.StandardError.ReadToEndAsync();
            if (!proc.WaitForExit(10_000))
            {
                try { proc.Kill(entireProcessTree: true); } catch (Exception) { }
                return "its mode could not be set to 600 (wsl.exe did not answer)";
            }
            return proc.ExitCode == 0 ? null : $"its mode could not be set to 600 ({err.GetAwaiter().GetResult().Trim()})";
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return $"its mode could not be set to 600 ({ex.Message})";
        }
    }

    private static bool FolderExists(string? dir)
    {
        try { return dir is not null && Directory.Exists(dir); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    // writes the record when it changed (removes the file when it is empty); an error, or null
    private static string? Record(string installsPath, IReadOnlyList<string> remembered, IEnumerable<string> next)
    {
        var list = next.Distinct(PathComparer).ToList();
        if (list.SequenceEqual(remembered, PathComparer)) return null;
        try
        {
            if (list.Count == 0) File.Delete(installsPath);
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(installsPath)!);
                // written beside the record, then moved over it: a failed write leaves the previous record whole
                var tmp = installsPath + ".tmp";
                try
                {
                    AppPaths.WriteAllTextPrivate(tmp, JsonSerializer.Serialize(list));
                    File.Move(tmp, installsPath, overwrite: true);
                }
                catch
                {
                    try { File.Delete(tmp); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                    throw;
                }
            }
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return $"{installsPath}: {ex.Message}"; }
    }

    /// <summary>The distros' files the hook was installed to, as remembered; empty when there is no record or it cannot
    /// be read (for the settings page, which only shows it; Install and Remove use <see cref="ReadRecord"/>).</summary>
    internal static IReadOnlyList<string> Remembered(string installsPath) => ReadRecord(installsPath, out var list) is null ? list : [];

    /// <summary>
    /// Reads the record: null with <paramref name="list"/> filled (empty when there is no record file), or an error
    /// when the file is there but cannot be read or is not a list of paths. Install and Remove stop on that error
    /// instead of replacing the record, which would forget the distros it names.
    /// </summary>
    internal static string? ReadRecord(string installsPath, out IReadOnlyList<string> list)
    {
        list = [];
        string text;
        try { text = File.ReadAllText(installsPath); }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return $"{installsPath}: {ex.Message}"; }
        try
        {
            var read = JsonSerializer.Deserialize<List<string?>>(text) ?? throw new JsonException("null instead of a list");
            list = read.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!).Distinct(PathComparer).ToList();
            return null;
        }
        catch (JsonException ex)
        {
            return $"{installsPath}: not a list of the WSL files PhoneBox installed its hook to ({ex.Message}); fix or delete it";
        }
    }
}
