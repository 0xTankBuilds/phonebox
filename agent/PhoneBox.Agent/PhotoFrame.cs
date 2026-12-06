using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Enumeration;
using System.Security.Cryptography;
using System.Text;

namespace PhoneBox.Agent;

/// <summary>The settings page's request to list the albums of an Immich server (never logged).</summary>
public sealed record ImmichAlbumsRequest(string? Url, string? Key);

/// <summary>
/// Settings › General › Photo frame. The folder stays on this computer (a local path names the user); so do the Immich
/// address and API key, which are only used by the agent and never go to the phone.
/// </summary>
public sealed class PhotoFrameConfig
{
    public const string SourceFolder = "folder", SourceImmich = "immich";

    /// <summary>"folder" (default) or "immich".</summary>
    public string Source { get; set; } = SourceFolder;
    public string Folder { get; set; } = "";
    public bool Subfolders { get; set; } = true;
    public string ImmichUrl { get; set; } = "";
    public string ImmichKey { get; set; } = "";
    /// <summary>The album's id and its name (the name is only for the settings page).</summary>
    public string ImmichAlbum { get; set; } = "";
    public string ImmichAlbumName { get; set; } = "";
}

/// <summary>
/// Photos for the Photo frame widget from one folder on this computer (a synced OneDrive, Dropbox or iCloud folder
/// works too) or from one Immich album. The phone gets ids and asks for one photo at a time; large photos are scaled down here first, so an old
/// phone never decodes a camera original. Nothing is scanned or served while no enabled page shows the widget, and
/// files that are only in the cloud are skipped, so a slideshow never downloads a whole synced library.
/// </summary>
public sealed partial class PhotoFrame(ConfigStore config, ILogger<PhotoFrame> log)
{
    internal const string WidgetType = "photos", NameOption = "filename";
    private const int MaxNameLength = 120;
    internal const int MaxFiles = 5000, MaxEntries = 50_000, LongEdge = 1600;
    internal const long MaxSourceBytes = 60L * 1024 * 1024;
    /// <summary>What an old phone is sent as it is: at most this many pixels and 8192 px a side.</summary>
    internal const long MaxPhonePixels = 4096L * 4096, MaxDecodePixels = 100_000_000;
    private const long OriginalMaxBytes = 6L * 1024 * 1024;
    private const int HeadBytes = 256 * 1024;
    private static readonly TimeSpan ScanEvery = TimeSpan.FromMinutes(5);
    private static readonly string[] Extensions = [".jpg", ".jpeg", ".png", ".webp", ".gif"];
    // ids the phone sees are keyed per run, so a paired phone can't confirm guessed file names
    private static readonly byte[] IdKey = RandomNumberGenerator.GetBytes(32);

    /// <summary>
    /// One photo of the source; <c>Path</c> is the file path for a folder, the source's own reference otherwise.
    /// <c>Name</c> is the caption a widget with "Show the file name" gets: the file name without folder or extension.
    /// </summary>
    internal sealed record Photo(string Id, string Path, long Length, long Ticks, string? Name = null);
    /// <summary>
    /// The photos of one selection (<see cref="IPhotoSource.Key"/>) as of the last scan. <c>Transient</c> marks an
    /// <c>Error</c> that is the network's doing (the server can't be reached), not the settings': the last good list stays.
    /// </summary>
    internal sealed record Library(string Key, IReadOnlyList<Photo> Photos, long ScannedAt, string? Error, bool Transient = false);

    /// <summary>Where the photos come from. One is chosen from the settings; the frame scans it in the background and asks it for one photo at a time.</summary>
    internal interface IPhotoSource
    {
        /// <summary>What was chosen (for a folder: the path and its options). A list or scaled copy kept for another key is dropped.</summary>
        string Key { get; }
        /// <summary>What the phone is told when a scan throws; never a path or address.</summary>
        string ScanError { get; }
        /// <summary>
        /// Lists the photos. Blocks, so it runs on a worker; a problem the phone can show goes in <see cref="Library.Error"/>.
        /// <paramref name="ct"/> is cancelled when the result is no longer wanted (the source changed or no page shows the widget).
        /// </summary>
        Library Scan(CancellationToken ct);
        /// <summary>One photo ready for the phone, or the reason it can't be served.</summary>
        Task<(byte[]? Bytes, string? Type, string? Error)> Fetch(Photo photo, CancellationToken ct);
    }

    private readonly Lock _gate = new();
    private Library? _library;
    private Task? _scan;
    private CancellationTokenSource? _scanStop; // cancelled when the scan in flight is no longer wanted; used under _gate
    private (string Key, int Generation)? _scanKey;
    // bumped when the photo source setting is cleared or changed: a scan or conversion from before must not write back
    private int _generation;
    private readonly SemaphoreSlim _convert = new(1, 1);
    private readonly HashSet<string> _failed = []; // cache keys of photos that couldn't be converted

    /// <summary>Test seam: where scaled copies are kept.</summary>
    internal string CacheDir { get; init; } = System.IO.Path.Combine(AppPaths.LocalDir, "photos-cache");
    /// <summary>Test seam: the clock (Environment.TickCount64).</summary>
    internal Func<long> Now { get; init; } = () => Environment.TickCount64;
    /// <summary>Test seam: lists a folder (<see cref="Scan"/>).</summary>
    internal Func<string, bool, Library> Scanner { get; init; } = Scan;

    /// <summary>Test seam: scans now and waits for it.</summary>
    internal void ScanNow()
    {
        lock (_gate) _library = null;
        // nothing is set up: nothing to scan, the same as List() (which clears the cache and shows nothing)
        if (Source(config.Get().Photos) is not { } source) { ForgetCache(); return; }
        Current(source, wait: true);
    }

    /// <summary>The source chosen in the settings; null while none is set up.</summary>
    private IPhotoSource? Source(PhotoFrameConfig cfg)
    {
        if (cfg.Source == PhotoFrameConfig.SourceImmich)
            return ImmichClient.ParseServer(cfg.ImmichUrl) is { } server && cfg.ImmichKey.Length > 0 && cfg.ImmichAlbum.Length > 0
                ? new ImmichSource(this, server, cfg.ImmichKey, cfg.ImmichAlbum) : null;
        return string.IsNullOrWhiteSpace(cfg.Folder) ? null : new FolderSource(this, log, cfg.Folder.Trim(), cfg.Subfolders);
    }

    /// <summary>
    /// An enabled page shows photos through the Photo frame widget or a page's photo background; with neither,
    /// the folder is never scanned and no photo is served.
    /// </summary>
    public bool Shown() => config.Get().Widgets(enabledPagesOnly: true).Any(w => w.Type == WidgetType)
        || config.Get().Pages.Any(p => p.Enabled && p.PhotoBg is { Enabled: true, Source: not PhotoBgConfig.ImageSource });

    /// <summary>The photo ids, or an error the phone can show (never a local path).</summary>
    public (IReadOnlyList<string> Ids, string? Error, bool Scanning) List()
    {
        if (Source(config.Get().Photos) is not { } source) { ForgetCache(); return ([], null, false); }
        if (!Shown()) { CancelScan(); return ([], "Add a Photo frame widget to a page to show photos", false); }
        var lib = Current(source, wait: false);
        if (lib is null) return ([], null, true);
        return (lib.Photos.Select(p => p.Id).ToList(), lib.Error, false);
    }

    /// <summary>The library for this source; scans in the background when it is missing or older than five minutes.</summary>
    private Library? Current(IPhotoSource source, bool wait)
    {
        Task? scan;
        lock (_gate)
        {
            var lib = _library;
            var fresh = lib is not null && lib.Key == source.Key;
            if (fresh && Now() - lib!.ScannedAt < ScanEvery.TotalMilliseconds) return lib;
            var gen = _generation;
            var key = (source.Key, gen);
            if (_scan is null || _scanKey != key)
            {
                _scanStop?.Cancel(); // an older scan for another selection has nothing left to do
                _scanKey = key;
                var stop = _scanStop = new CancellationTokenSource();
                Task? launched = null;
                launched = _scan = Task.Run(() =>
                {
                    Library? next;
                    try { next = source.Scan(stop.Token); }
                    catch (OperationCanceledException) when (stop.IsCancellationRequested) { next = null; } // not wanted any more: nothing to publish
                    catch (Exception ex)
                    {
                        log.LogDebug("photo scan: {Msg}", ex.Message);
                        next = new(source.Key, [], 0, source.ScanError);
                    }
                    // always cleared for the active scan; stale scans from a cleared/switched folder are dropped, and
                    // so is an older scan for the same selection that no longer owns the slot. The cache is cleaned in
                    // the same lock, so a copy cached for a folder chosen since can't be deleted by this scan.
                    lock (_gate)
                    {
                        if (next is not null && _scan == launched && _generation == gen && _scanKey == key)
                        {
                            // a server that can't be reached right now doesn't empty a slideshow that was showing photos
                            _library = next.Transient && _library is { } good && good.Key == next.Key && good.Photos.Count > 0
                                ? good with { ScannedAt = Now() } : next with { ScannedAt = Now() };
                            try { CleanCacheLocked(next); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                        }
                        if (_scan == launched) { _scan = null; _scanKey = null; }
                        if (_scanStop == stop) _scanStop = null;
                        stop.Dispose();
                    }
                });
            }
            scan = _scan!;
            if (fresh && !wait) return lib; // the old list until the new scan is done
        }
        if (!wait) return null;
        scan.Wait(TimeSpan.FromSeconds(30));
        lock (_gate) return _library;
    }

    /// <summary>
    /// Lists the images in the folder: bounded, no hidden or system files, no links (symlinks or junctions, files or
    /// folders), nothing that is only in the cloud. Cloud-synced files themselves are reparse points too, so they are
    /// told apart from links by their link target, not by the attribute.
    /// </summary>
    internal static Library Scan(string root, bool subfolders)
    {
        var key = FolderKey(root, subfolders);
        if (RefuseRoot(root) is { } refused) return new(key, [], 0, refused);
        var full = System.IO.Path.GetFullPath(root);
        var photos = new List<Photo>();
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = subfolders, MaxRecursionDepth = 6, IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.Hidden | FileAttributes.System,
        };
        var files = new FileSystemEnumerable<FileInfo>(full, (ref FileSystemEntry e) => (FileInfo)e.ToFileSystemInfo(), options)
        {
            ShouldIncludePredicate = (ref FileSystemEntry e) => !e.IsDirectory,
            // a junction or symlinked folder is never entered; a cloud-synced folder (reparse point, no target) is
            ShouldRecursePredicate = (ref FileSystemEntry e) =>
                (e.Attributes & FileAttributes.ReparsePoint) == 0 || e.ToFileSystemInfo().LinkTarget is null,
        };
        var seen = 0;
        try
        {
            foreach (var f in files)
            {
                if (++seen > MaxEntries) break;
                try
                {
                    if (!Extensions.Contains(f.Extension.ToLowerInvariant()) || CloudOnly(f.Attributes) || IsLink(f.Attributes, () => f.LinkTarget)) continue;
                    if (f.Length is <= 0 or > MaxSourceBytes) continue;
                    photos.Add(new Photo(IdOf(full, System.IO.Path.GetRelativePath(full, f.FullName)), f.FullName, f.Length, f.LastWriteTimeUtc.Ticks, CaptionOf(f.Name)));
                    if (photos.Count >= MaxFiles) break;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } // gone or locked while syncing: the rest still counts
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            if (photos.Count == 0) return new(key, [], 0, "The photo folder can't be read");
        }
        photos.Sort((a, b) => string.CompareOrdinal(a.Path, b.Path));
        return new(key, photos, 0, photos.Count == 0 ? "No photos in the folder" : null);
    }

    internal static string FolderKey(string root, bool subfolders) => "folder\n" + root + "\n" + (subfolders ? "1" : "0");

    /// <summary>A symlink or junction (a reparse point with a target), not a cloud-synced file or folder (no target).</summary>
    internal static bool IsLink(FileAttributes attributes, Func<string?> linkTarget) =>
        (attributes & FileAttributes.ReparsePoint) != 0 && linkTarget() is not null;

    // Windows cloud placeholders (OneDrive Files On-Demand and others): reading them downloads the file.
    internal const FileAttributes RecallOnOpen = (FileAttributes)0x00040000;
    internal const FileAttributes RecallOnDataAccess = (FileAttributes)0x00400000;
    internal static bool CloudOnly(FileAttributes a) => (a & (FileAttributes.Offline | RecallOnOpen | RecallOnDataAccess)) != 0;

    internal static string IdOf(string root, string relativePath)
    {
        var data = Encoding.UTF8.GetBytes(System.IO.Path.TrimEndingDirectorySeparator(root) + "\n" + relativePath.Replace('\\', '/'));
        return Convert.ToHexStringLower(HMACSHA256.HashData(IdKey, data))[..16];
    }

    /// <summary>The name of a photo's scaled copy: its full path, size and time, never sent anywhere.</summary>
    private static string CacheKey(Photo p) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(p.Path)))[..20] + $"-{p.Ticks:x}-{p.Length:x}";

    /// <summary>
    /// The caption for a file name: the last part after any / or \ (a server's name may carry one on any system), without
    /// its extension, control characters or direction overrides, at most <see cref="MaxNameLength"/> characters. Null when
    /// nothing is left (".jpg").
    /// </summary>
    internal static string? CaptionOf(string? fileName)
    {
        if (string.IsNullOrEmpty(fileName)) return null;
        var name = fileName[(fileName.LastIndexOfAny(['/', '\\']) + 1)..];
        var dot = name.LastIndexOf('.');
        if (dot >= 0) name = name[..dot];
        name = new string(name.Where(c => !char.IsControl(c) && c is not (>= '\u202A' and <= '\u202E') and not (>= '\u2066' and <= '\u2069')).ToArray()).Trim();
        if (name.Length > MaxNameLength) name = name[..(char.IsHighSurrogate(name[MaxNameLength - 1]) ? MaxNameLength - 1 : MaxNameLength)];
        return name.Length > 0 ? name : null;
    }

    /// <summary>Folders too broad to show as a photo frame: a drive or file-system root, the home folder itself, system folders.</summary>
    internal static string? RefuseRoot(string root)
    {
        if (string.IsNullOrWhiteSpace(root) || !System.IO.Path.IsPathFullyQualified(root)) return "Choose a full folder path in Settings › General";
        string full;
        try { full = System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(root)); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { return "Choose a full folder path in Settings › General"; }
        if (full.StartsWith(@"\\", StringComparison.Ordinal) || full.StartsWith("//", StringComparison.Ordinal)) return "Network paths aren't supported; use a folder on this computer";
        if (OperatingSystem.IsWindows())
            try { if (new DriveInfo(full).DriveType == DriveType.Network) return "Network drives aren't supported; use a folder on this computer"; }
            catch (ArgumentException) { }
        var home = System.IO.Path.TrimEndingDirectorySeparator(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        var cmp = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        bool Same(string? other) => !string.IsNullOrEmpty(other) && string.Equals(full, System.IO.Path.TrimEndingDirectorySeparator(other), cmp);
        bool Under(string? other) => !string.IsNullOrEmpty(other)
            && (Same(other) || full.StartsWith(System.IO.Path.TrimEndingDirectorySeparator(other) + System.IO.Path.DirectorySeparatorChar, cmp));
        if (System.IO.Path.GetPathRoot(full) is { } r && Same(r)) return "Choose a photo folder, not a whole drive";
        if (Same(home) || Same(System.IO.Path.GetDirectoryName(home))) return "Choose a photo folder, not your whole home folder";
        if (Under(Environment.GetFolderPath(Environment.SpecialFolder.Windows)) || Under(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles))
            || Under(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)) || Under(AppPaths.ConfigDir)
            || (!OperatingSystem.IsWindows() && (Under("/etc") || Under("/proc") || Under("/sys") || Under("/dev") || Under("/System") || Under("/Library") || Under("/usr"))))
            return "Choose a photo folder, not a system folder";
        if (!Directory.Exists(full)) return "The photo folder doesn't exist";
        return null;
    }

    /// <summary>After the settings are saved: a cleared source takes its scaled copies with it, widget or not.</summary>
    public void SettingsSaved()
    {
        if (Source(config.Get().Photos) is not { } source) { ForgetCache(); return; }
        var key = source.Key;
        // every option of the source counts as much as the source: a recursive scan in flight must not publish after it was turned off
        var shown = Shown();
        lock (_gate)
        {
            if (_library is { } lib && lib.Key != key) { _library = null; _generation++; _scanStop?.Cancel(); }
            else if (_scanKey is { } sk && sk.Key != key) { _generation++; _scanStop?.Cancel(); }
            if (!shown) _scanStop?.Cancel(); // the widget is gone: a scan in flight stops asking the source for more
        }
    }

    /// <summary>No enabled page shows the widget: a scan in flight has no use, so it stops (the same source keeps running otherwise).</summary>
    private void CancelScan() { lock (_gate) _scanStop?.Cancel(); }

    /// <summary>One photo, scaled down when it is large; null with a reason when it can't be served.</summary>
    public async Task<(byte[]? Bytes, string? Type, string? Error)> Get(string? id, CancellationToken ct)
    {
        if (!Shown()) { CancelScan(); return (null, null, "Add a Photo frame widget to a page to show photos"); }
        if (string.IsNullOrEmpty(id) || Source(config.Get().Photos) is not { } source) return (null, null, "Unknown photo");
        var lib = Current(source, wait: false);
        if (lib?.Photos.FirstOrDefault(p => p.Id == id) is not { } photo) return (null, null, "Unknown photo");
        return await source.Fetch(photo, ct);
    }

    /// <summary>
    /// The caption of one photo (its file name without folder or extension), only for the asking Photo frame widget
    /// ("pageId/widgetId", see <see cref="PanelWidgets.Find"/>) on an enabled page this phone shows, with "Show the file
    /// name" on. Null otherwise: another widget's option does not count, and the photo background never gets one.
    /// </summary>
    public string? NameOf(string? id, string? deviceId, string? widget)
    {
        var c = config.Get();
        if (PanelWidgets.Find(c, deviceId, widget, WidgetType)?.Bool(NameOption) != true) return null;
        if (string.IsNullOrEmpty(id) || Source(c.Photos) is not { } source) return null;
        return Current(source, wait: false)?.Photos.FirstOrDefault(p => p.Id == id)?.Name;
    }

    /// <summary>Photos from one folder on this computer.</summary>
    private sealed class FolderSource(PhotoFrame owner, ILogger<PhotoFrame> log, string root, bool subfolders) : IPhotoSource
    {
        public string Key { get; } = FolderKey(root, subfolders);
        public string ScanError => "The photo folder can't be read";
        public Library Scan(CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested(); // a folder scan is bounded and not interrupted once it runs
            return owner.Scanner(root, subfolders) with { Key = Key };
        }

        public async Task<(byte[]? Bytes, string? Type, string? Error)> Fetch(Photo photo, CancellationToken ct)
        {
            try
            {
                // checked again now: the file, or a folder on its way, may have become a link since the scan
                var fi = new FileInfo(photo.Path);
                var cmp = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
                var full = System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(root));
                if (!fi.Exists || !fi.FullName.StartsWith(full + System.IO.Path.DirectorySeparatorChar, cmp)
                    || IsLink(fi.Attributes, () => fi.LinkTarget) || CloudOnly(fi.Attributes) || fi.Length is <= 0 or > MaxSourceBytes)
                    return (null, null, "That photo is no longer available");
                for (var d = fi.Directory; d is not null && d.FullName.Length > full.Length; d = d.Parent)
                    if (IsLink(d.Attributes, () => d.LinkTarget)) return (null, null, "That photo is no longer available");
                return await owner.Prepare(photo with { Length = fi.Length, Ticks = fi.LastWriteTimeUtc.Ticks }, ct);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException
                                           or OutOfMemoryException or System.Runtime.InteropServices.ExternalException)
            {
                log.LogDebug("photo {Id}: {Msg}", photo.Id, ex.Message);
                return (null, null, "That photo can't be shown");
            }
        }
    }

    internal async Task<(byte[]? Bytes, string? Type, string? Error)> Prepare(Photo photo, CancellationToken ct)
    {
        int generation;
        lock (_gate) generation = _generation;
        var head = new byte[(int)Math.Min(HeadBytes, photo.Length)];
        int got;
        await using (var s = new FileStream(photo.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            got = await s.ReadAtLeastAsync(head, head.Length, throwOnEndOfStream: false, ct);
        if (MimeOf(head.AsSpan(0, got)) is not { } mime) return (null, null, "That photo can't be shown");
        var size = SizeOf(head.AsSpan(0, got), mime);
        if (size is { } invalid && (invalid.W <= 0 || invalid.H <= 0)) return (null, null, "That photo can't be shown");
        // only a known, moderate size goes to the phone as it is: a small file can still be 20000 x 20000 pixels
        var phoneSafe = size is { } d && d.W <= 8192 && d.H <= 8192 && (long)d.W * d.H <= MaxPhonePixels && photo.Length <= OriginalMaxBytes;

        var key = CacheKey(photo);
        var cached = System.IO.Path.Combine(CacheDir, key + ".jpg");
        if (File.Exists(cached)) return (await File.ReadAllBytesAsync(cached, ct), "image/jpeg", null);
        if ((mime is "image/gif" or "image/webp" || photo.Length <= 400_000) && phoneSafe)
            return (await File.ReadAllBytesAsync(photo.Path, ct), mime, null);

        bool failed;
        lock (_gate) failed = _failed.Contains(key);
        var decodable = mime is "image/jpeg" or "image/png" && (size is null ? photo.Length <= 30L * 1024 * 1024 : (long)size.Value.W * size.Value.H <= MaxDecodePixels);
        if (decodable && !failed)
        {
            await _convert.WaitAsync(ct);
            try
            {
                if (File.Exists(cached)) return (await File.ReadAllBytesAsync(cached, ct), "image/jpeg", null);
                byte[]? jpeg = null;
                try { jpeg = Scale(photo.Path, ct); }
                catch (Exception ex) when (ex is OutOfMemoryException or ArgumentException or IOException or System.Runtime.InteropServices.ExternalException)
                {
                    // GDI+ answers a damaged or half-synced file with OutOfMemoryException: remember it, don't decode it every round
                    log.LogDebug("photo {Id} can't be converted: {Msg}", photo.Id, ex.Message);
                    lock (_gate) { if (_failed.Count > 1000) _failed.Clear(); _failed.Add(key); }
                }
                if (jpeg is not null)
                {
                    WriteCache(cached, jpeg, generation);
                    return (jpeg, "image/jpeg", null);
                }
            }
            finally { _convert.Release(); }
        }
        return phoneSafe ? (await File.ReadAllBytesAsync(photo.Path, ct), mime, null) : (null, null, "That photo is too large to show");
    }

    /// <summary>Writes a scaled copy to a temporary owner-only file first, so a reader never sees half of one.</summary>
    private void WriteCache(string path, byte[] jpeg, int generation)
    {
        // under the same lock as ForgetCache: a copy is either written before the folder was cleared (and deleted with
        // the rest) or not at all
        lock (_gate)
        {
            if (generation != _generation) return;
            Directory.CreateDirectory(CacheDir);
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(CacheDir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            var tmp = path + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
            using (var f = AppPaths.CreatePrivate(tmp)) f.Write(jpeg);
            File.Move(tmp, path, overwrite: true);
        }
    }

    /// <summary>
    /// After a scan, under <see cref="_gate"/> (the lock WriteCache publishes with, so a copy being written is never
    /// pulled away mid-move): scaled copies of photos that are gone, changed or in another folder are deleted.
    /// </summary>
    private void CleanCacheLocked(Library lib)
    {
        var keep = lib.Photos.Select(p => CacheKey(p) + ".jpg").ToHashSet(StringComparer.Ordinal);
        if (!Directory.Exists(CacheDir)) return;
        foreach (var f in Directory.EnumerateFiles(CacheDir))
            if (!keep.Contains(System.IO.Path.GetFileName(f))) try { File.Delete(f); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>No folder any more: no scaled copies of its photos either.</summary>
    private void ForgetCache()
    {
        lock (_gate)
        {
            _scanStop?.Cancel();
            _library = null;
            _scan = null;
            _scanKey = null;
            _generation++;
            try { if (Directory.Exists(CacheDir)) Directory.Delete(CacheDir, recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>The image type from its first bytes; a file named .jpg that isn't one is refused.</summary>
    internal static string? MimeOf(ReadOnlySpan<byte> b) =>
        b.Length >= 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF ? "image/jpeg"
        : b.Length >= 8 && b[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }) ? "image/png"
        : b.Length >= 6 && (b[..6].SequenceEqual("GIF87a"u8) || b[..6].SequenceEqual("GIF89a"u8)) ? "image/gif"
        : b.Length >= 12 && b[..4].SequenceEqual("RIFF"u8) && b[8..12].SequenceEqual("WEBP"u8) ? "image/webp"
        : null;

    /// <summary>Width and height from the image's own header (PNG IHDR, GIF screen, WebP VP8/VP8L/VP8X, JPEG SOFn); null when unknown.</summary>
    internal static (int W, int H)? SizeOf(ReadOnlySpan<byte> b, string mime)
    {
        switch (mime)
        {
            case "image/png" when b.Length >= 24:
            {
                var w = BinaryPrimitives.ReadUInt32BigEndian(b[16..]);
                var h = BinaryPrimitives.ReadUInt32BigEndian(b[20..]);
                return ((int)Math.Min(w, int.MaxValue), (int)Math.Min(h, int.MaxValue));
            }
            case "image/gif" when b.Length >= 10:
                return (BinaryPrimitives.ReadUInt16LittleEndian(b[6..]), BinaryPrimitives.ReadUInt16LittleEndian(b[8..]));
            case "image/webp" when b.Length >= 30:
                if (b[12..16].SequenceEqual("VP8 "u8)) return (BinaryPrimitives.ReadUInt16LittleEndian(b[26..]) & 0x3FFF, BinaryPrimitives.ReadUInt16LittleEndian(b[28..]) & 0x3FFF);
                if (b[12..16].SequenceEqual("VP8L"u8) && b.Length >= 25)
                {
                    var bits = BinaryPrimitives.ReadUInt32LittleEndian(b[21..]);
                    return ((int)(bits & 0x3FFF) + 1, (int)((bits >> 14) & 0x3FFF) + 1);
                }
                if (b[12..16].SequenceEqual("VP8X"u8))
                    return ((b[24] | b[25] << 8 | b[26] << 16) + 1, (b[27] | b[28] << 8 | b[29] << 16) + 1);
                return null;
            case "image/jpeg":
                var i = 2;
                while (i + 9 < b.Length)
                {
                    if (b[i] != 0xFF) { i++; continue; }
                    var marker = b[i + 1];
                    if (marker is 0xD8 or 0x01 or (>= 0xD0 and <= 0xD7) or 0xFF) { i += marker == 0xFF ? 1 : 2; continue; }
                    // SOF0..SOF15 except DHT (C4), JPG (C8) and DAC (CC) carry the frame size
                    if (marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC)
                        return (BinaryPrimitives.ReadUInt16BigEndian(b[(i + 7)..]), BinaryPrimitives.ReadUInt16BigEndian(b[(i + 5)..]));
                    if (marker == 0xDA) return null; // image data begins before any frame header: give up
                    i += 2 + BinaryPrimitives.ReadUInt16BigEndian(b[(i + 2)..]);
                }
                return null;
            default:
                return null;
        }
    }

    /// <summary>A JPEG whose long edge is at most <see cref="LongEdge"/>, turned upright; null where no converter is available.</summary>
    private static byte[]? Scale(string path, CancellationToken ct)
    {
#if WINDOWS
        using var src = System.Drawing.Image.FromFile(path);
        var orientation = src.PropertyIdList.Contains(0x0112) && src.GetPropertyItem(0x0112)?.Value is { Length: > 0 } v ? v[0] : 1;
        var scale = Math.Min(1.0, (double)LongEdge / Math.Max(src.Width, src.Height));
        int w = Math.Max(1, (int)Math.Round(src.Width * scale)), h = Math.Max(1, (int)Math.Round(src.Height * scale));
        using var bmp = new System.Drawing.Bitmap(w, h);
        using (var g = System.Drawing.Graphics.FromImage(bmp))
        {
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.Clear(System.Drawing.Color.Black);
            g.DrawImage(src, 0, 0, w, h);
        }
        // the EXIF orientation is lost when re-encoding, so it is applied to the (already small) pixels
        bmp.RotateFlip(orientation switch
        {
            2 => System.Drawing.RotateFlipType.RotateNoneFlipX, 3 => System.Drawing.RotateFlipType.Rotate180FlipNone,
            4 => System.Drawing.RotateFlipType.Rotate180FlipX, 5 => System.Drawing.RotateFlipType.Rotate90FlipX,
            6 => System.Drawing.RotateFlipType.Rotate90FlipNone, 7 => System.Drawing.RotateFlipType.Rotate270FlipX,
            8 => System.Drawing.RotateFlipType.Rotate270FlipNone, _ => System.Drawing.RotateFlipType.RotateNoneFlipNone,
        });
        var codec = System.Drawing.Imaging.ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == System.Drawing.Imaging.ImageFormat.Jpeg.Guid);
        using var ps = new System.Drawing.Imaging.EncoderParameters(1);
        ps.Param[0] = new System.Drawing.Imaging.EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 85L);
        using var ms = new MemoryStream();
        bmp.Save(ms, codec, ps);
        return ms.ToArray();
#else
        if (!OperatingSystem.IsMacOS()) return null;
        // sips keeps the EXIF orientation, which the WebView honours; its output isn't read, so it isn't redirected
        var tmp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "phonebox-photo-" + Guid.NewGuid().ToString("N") + ".jpg");
        try
        {
            var psi = new ProcessStartInfo("/usr/bin/sips") { UseShellExecute = false };
            foreach (var a in new[] { "-Z", LongEdge.ToString(System.Globalization.CultureInfo.InvariantCulture), "-s", "format", "jpeg", "-s", "formatOptions", "85", path, "--out", tmp })
                psi.ArgumentList.Add(a);
            using var p = Process.Start(psi);
            if (p is null) return null;
            // killed when the request goes away or after 20 s, so an abandoned conversion doesn't hold the queue
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(20_000);
            try { p.WaitForExitAsync(limit.Token).GetAwaiter().GetResult(); }
            catch (OperationCanceledException)
            {
                try { p.Kill(entireProcessTree: true); } catch { }
                ct.ThrowIfCancellationRequested();
                return null;
            }
            return p.ExitCode == 0 && File.Exists(tmp) ? File.ReadAllBytes(tmp) : null;
        }
        finally { try { File.Delete(tmp); } catch { } }
#endif
    }
}
