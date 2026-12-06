using System.Security.Cryptography;
using System.Text;

namespace PhoneBox.Agent;

/// <summary>
/// One picture per page for its photo background ("A picture for this page"), uploaded in Settings › Pages and kept
/// under the config folder as page-pictures/&lt;page id&gt;.&lt;ext&gt;. Each is a <see cref="WallpaperStore"/>, so
/// it takes the same pictures (JPEG, PNG or WEBP up to 4 MB, no SVG) and has the same revision, which the panel puts
/// in the address. A page that is removed loses its picture on the next save.
/// </summary>
public sealed class PagePictures(string? dir = null)
{
    /// <summary>The longest page id used as a file name as it is; a longer one is shortened and given a hash.</summary>
    internal const int MaxNameLength = 100;

    private readonly string _dir = dir ?? Path.Combine(AppPaths.ConfigDir, "page-pictures");
    private readonly Lock _gate = new();
    private readonly Dictionary<string, WallpaperStore> _stores = new(StringComparer.Ordinal);
    // A picture whose deletion failed (a file held open on Windows) gets a <name>.stale file next to it: never served
    // again, also after a restart, and deleted when it can be. If that marker itself cannot be written, the name stays
    // blocked in memory for the rest of this run, so a page that takes the id meanwhile is not served the old picture.
    private readonly HashSet<string> _stale = new(StringComparer.Ordinal);
    private string Marker(string name) => Path.Combine(_dir, name + ".stale");
    private void MarkStale(string name)
    {
        _stale.Add(name);
        try { Directory.CreateDirectory(_dir); File.WriteAllBytes(Marker(name), []); } catch { }
    }
    private bool Stale(string name) => _stale.Contains(name) || File.Exists(Marker(name));
    private void Unmark(string name)
    {
        _stale.Remove(name);
        try { File.Delete(Marker(name)); } catch { }
    }

    /// <summary>A page id as the settings make them (lower-case letters, digits and dashes): never a path.</summary>
    public static bool ValidId(string? id) =>
        id is { Length: > 0 } && id.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-');

    /// <summary>The file name for a page id: the id itself, or for a very long one (a long page title) its start, an
    /// underscore and a hash of the whole id, so every page id has a short name of its own. A page id never has an
    /// underscore, so no page id is the shortened name of another.</summary>
    internal static string Name(string id) => id.Length <= MaxNameLength ? id
        : id[..(MaxNameLength - 17)] + "_" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(id)))[..16];

    /// <summary>Whether a file name is one <see cref="Name"/> makes: a page id up to the longest length, or a shortened one.</summary>
    internal static bool OwnName(string name) => name.Length <= MaxNameLength && (ValidId(name)
        || (name.Length == MaxNameLength && name[MaxNameLength - 17] == '_'
            && ValidId(name[..(MaxNameLength - 17)]) && name[(MaxNameLength - 16)..].All(char.IsAsciiHexDigitLower)));

    private WallpaperStore? Store(string name)
    {
        lock (_gate)
        {
            if (!_stores.TryGetValue(name, out var store)) _stores[name] = store = new WallpaperStore(_dir, name, "page picture");
            return store;
        }
    }

    /// <summary>The page's store, or null for anything that is not a page id. A picture left by a failed deletion is
    /// deleted first, and while it can't be the page has no picture.</summary>
    private WallpaperStore? For(string? id)
    {
        if (!ValidId(id)) return null;
        var name = Name(id!);
        var store = Store(name)!;
        lock (_gate)
        {
            if (!Stale(name)) return store;
            if (store.Remove() is not null) return null;
            Unmark(name);
            return Stale(name) ? null : store;
        }
    }

    /// <summary>The page picture's revision, or null when the page has none.</summary>
    public long? Revision(string? id) => For(id)?.Revision();

    /// <summary>The page picture and its content type, or null when the page has none.</summary>
    public (byte[] Bytes, string ContentType)? Read(string? id) => For(id)?.Read();

    /// <returns>An error message, or null on success.</returns>
    public string? Save(string? id, byte[]? bytes)
    {
        if (!ValidId(id)) return "Unknown page";
        return For(id) is { } store ? store.Save(bytes) : "The previous page picture is in use and could not be replaced. Try again in a moment.";
    }

    /// <returns>An error message when a file could not be deleted, or null. A picture that could not be deleted is not
    /// served any more, and is deleted the next time the page's picture is asked for.</returns>
    public string? Remove(string? id)
    {
        if (!ValidId(id)) return null;
        var name = Name(id!);
        var error = Store(name)!.Remove();
        if (error is not null) lock (_gate) MarkStale(name);
        return error;
    }

    /// <summary>
    /// After a settings save: deletes the pictures of the pages that were saved before and are not among the ids the
    /// save kept (<paramref name="kept"/>: the explicit ids it was sent, in the form the settings store them; a page
    /// removed in the settings loses its picture even if a new page there is then given its freed id), then those of
    /// any page that no longer exists.
    /// </summary>
    public void SettingsSaved(IEnumerable<string> before, IEnumerable<string> kept, Func<IEnumerable<string>> liveIds)
    {
        var keep = new HashSet<string>(kept, StringComparer.Ordinal);
        foreach (var id in before.Where(id => !keep.Contains(id)).Distinct(StringComparer.Ordinal)) Remove(id);
        Cleanup(liveIds);
    }

    /// <summary>Deletes the pictures of pages that no longer exist (removed, or renamed into another id).</summary>
    public void Cleanup(Func<IEnumerable<string>> liveIds)
    {
        if (!Directory.Exists(_dir)) return;
        var keep = new HashSet<string>(liveIds().Where(ValidId).Select(Name), StringComparer.Ordinal);
        List<string> dead;
        try
        {
            dead = Directory.EnumerateFiles(_dir)
                // a .tmp is an upload in progress (under the store's lock) or left by a crash: harmless either way
                .Where(f => !f.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) && !f.EndsWith(".stale", StringComparison.Ordinal))
                .Select(f => Path.GetFileNameWithoutExtension(f))
                .Where(name => !keep.Contains(name))
                .Distinct(StringComparer.Ordinal).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return; }
        foreach (var name in dead)
        {
            // a name that is not one this class writes is never served, so it is left alone
            if (!OwnName(name)) continue;
            // a file that stays (held open) is tried again at the next save: its page is gone, so it is never served
            if (Store(name)!.Remove() is null) lock (_gate) { _stores.Remove(name); Unmark(name); }
            else lock (_gate) MarkStale(name); // nor to a page that later takes the id
        }
    }
}
