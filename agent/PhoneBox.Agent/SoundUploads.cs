using System.Security.Cryptography;

namespace PhoneBox.Agent;

/// <summary>
/// Custom notification audio clips the user uploads in Settings › Display (MP3, WAV or OGG, 512 KB max), kept under
/// the config folder as sounds/&lt;kind&gt;.&lt;ext&gt;. When present for a kind (<c>finish</c>, <c>approval</c>, or
/// <c>notify</c>), the panel plays it instead of the built-in synthesized tone, falling back to the tone on failure.
/// </summary>
public sealed class SoundUploads(string? soundsDir = null)
{
    public const int MaxBytes = 512 * 1024;

    public static readonly string[] Kinds = ["finish", "approval", "notify"];

    private static readonly Dictionary<string, string> ExtensionByContentType = new(StringComparer.OrdinalIgnoreCase)
    {
        ["audio/mpeg"] = ".mp3",
        ["audio/mp3"] = ".mp3",
        ["audio/wav"] = ".wav",
        ["audio/wave"] = ".wav",
        ["audio/x-wav"] = ".wav",
        ["audio/ogg"] = ".ogg",
        ["application/ogg"] = ".ogg",
    };

    private static readonly string[] StoredExtensions = [".mp3", ".wav", ".ogg"];

    private readonly string _dir = soundsDir ?? Path.Combine(AppPaths.ConfigDir, "sounds");
    private readonly Lock _gate = new();
    private readonly Dictionary<string, long> _revisionCache = new(StringComparer.Ordinal);

    public static bool IsValidKind(string? kind) =>
        kind is not null && Kinds.Contains(kind, StringComparer.Ordinal);

    /// <summary>A value that changes when the uploaded sound is replaced or removed, or null when none was uploaded.</summary>
    public long? Revision(string kind)
    {
        if (!IsValidKind(kind)) return null;
        lock (_gate)
        {
            if (_revisionCache.TryGetValue(kind, out var cached)) return cached;
            if (Read(kind) is not { } found) return null;
            return _revisionCache[kind] = ContentRevision(found.Bytes);
        }
    }

    internal static long ContentRevision(byte[] bytes) => BitConverter.ToInt64(SHA256.HashData(bytes));

    /// <summary>The uploaded clip for a sound kind and its canonical content type, or null when none was uploaded.</summary>
    public (byte[] Bytes, string ContentType)? Read(string kind)
    {
        if (!IsValidKind(kind)) return null;
        lock (_gate)
        {
            foreach (var ext in StoredExtensions)
            {
                var path = PathFor(kind, ext);
                if (!File.Exists(path)) continue;
                try { return (File.ReadAllBytes(path), CanonicalContentType(ext)); }
                catch { return null; }
            }
            return null;
        }
    }

    /// <summary>
    /// Reads a request body up to <see cref="MaxBytes"/> (plus one byte, to tell "too large" from "exactly the limit");
    /// null means the upload is too large.
    /// </summary>
    public static async Task<byte[]?> ReadBounded(Stream body)
    {
        var buf = new byte[MaxBytes + 1];
        var total = 0;
        int read;
        while ((read = await body.ReadAsync(buf.AsMemory(total, buf.Length - total))) > 0)
        {
            total += read;
            if (total > MaxBytes) return null;
        }
        return buf[..total];
    }

    /// <returns>An error message, or null on success.</returns>
    public string? Save(string kind, string? contentType, byte[]? bytes)
    {
        if (!IsValidKind(kind)) return "Unknown notification sound";
        if (bytes is null) return $"The sound is larger than {MaxBytes / 1024} KB";
        if (bytes.Length == 0) return "The file is empty";
        var type = contentType?.Split(';')[0].Trim() ?? "";
        string ext;
        if (type.Equals("application/octet-stream", StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(type))
        {
            ext = SniffExtension(bytes) ?? "";
            if (ext.Length == 0) return "Only MP3, WAV or OGG sounds are supported";
        }
        else if (!ExtensionByContentType.TryGetValue(type, out ext!))
        {
            return "Only MP3, WAV or OGG sounds are supported";
        }
        if (!LooksValid(ext, bytes)) return $"That does not look like a valid {ext[1..].ToUpperInvariant()} file";

        Directory.CreateDirectory(_dir);
        var target = PathFor(kind, ext);
        var tmp = target + ".tmp";
        lock (_gate)
        {
            try
            {
                File.WriteAllBytes(tmp, bytes);
                File.Move(tmp, target, overwrite: true);
            }
            finally
            {
                try { File.Delete(tmp); } catch { }
            }
            RemoveLocked(kind, exceptExtension: ext);
            if (StoredExtensions.Any(other => other != ext && File.Exists(PathFor(kind, other))))
            {
                try { File.Delete(target); } catch { }
                _revisionCache.Remove(kind);
                return "The previous sound is in use and could not be replaced. Try again in a moment.";
            }
            _revisionCache[kind] = ContentRevision(bytes);
        }
        return null;
    }

    /// <summary>Deletes a notification kind's custom sound, in whichever format it was saved.</summary>
    public bool Remove(string kind)
    {
        if (!IsValidKind(kind)) return false;
        lock (_gate)
        {
            var removed = RemoveLocked(kind);
            _revisionCache.Remove(kind);
            return removed;
        }
    }

    private bool RemoveLocked(string kind, string? exceptExtension = null)
    {
        var removed = true;
        foreach (var ext in StoredExtensions)
        {
            if (ext == exceptExtension) continue;
            try { File.Delete(PathFor(kind, ext)); }
            catch (DirectoryNotFoundException) { }
            catch (IOException) { removed = false; }
            catch (UnauthorizedAccessException) { removed = false; }
        }
        return removed;
    }

    private string PathFor(string kind, string ext) => Path.Combine(_dir, kind + ext);

    private static string CanonicalContentType(string ext) => ext switch
    {
        ".mp3" => "audio/mpeg",
        ".wav" => "audio/wav",
        ".ogg" => "audio/ogg",
        _ => "application/octet-stream",
    };

    private static string? SniffExtension(byte[] bytes) =>
        LooksValid(".wav", bytes) ? ".wav"
        : LooksValid(".ogg", bytes) ? ".ogg"
        : LooksValid(".mp3", bytes) ? ".mp3"
        : null;

    private static bool LooksValid(string ext, byte[] bytes) => ext switch
    {
        // RIFF....WAVE
        ".wav" => bytes.Length >= 12
            && bytes[0] == (byte)'R' && bytes[1] == (byte)'I' && bytes[2] == (byte)'F' && bytes[3] == (byte)'F'
            && bytes[8] == (byte)'W' && bytes[9] == (byte)'A' && bytes[10] == (byte)'V' && bytes[11] == (byte)'E',
        // OggS
        ".ogg" => bytes.Length >= 4
            && bytes[0] == (byte)'O' && bytes[1] == (byte)'g' && bytes[2] == (byte)'g' && bytes[3] == (byte)'S',
        // ID3 tag or MPEG audio frame sync (11 set bits)
        ".mp3" => (bytes.Length >= 3 && bytes[0] == (byte)'I' && bytes[1] == (byte)'D' && bytes[2] == (byte)'3')
            || (bytes.Length >= 2 && bytes[0] == 0xFF && (bytes[1] & 0xE0) == 0xE0),
        _ => false,
    };
}
