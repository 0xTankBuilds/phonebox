#if WINDOWS
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NAudio.Wave;
using NAudio.Midi;
using System.Diagnostics;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Threading.Channels;
using Windows.Media;
using Windows.Media.Control;
using System.Windows.Forms;
using Windows.Management.Deployment;

namespace PhoneBox.Agent;

internal sealed partial class WindowsDeckNative(MediaMonitor? mediaMonitor = null, ILogger? log = null) : IDeckNative
{
    private static readonly ConcurrentDictionary<(int Pid, long Started), (string Raw, string Friendly)> ProcessNames = new();
    private readonly Lock _gate = new();
    private readonly Dictionary<string, (WasapiPlayer Output, WaveStream Reader, MMDevice Device)> _sounds = [];
    private readonly Dictionary<string, IDisposable> _hls = [];
    private GlobalSystemMediaTransportControlsSessionManager? _media;

    public event Action<string>? SoundStopped;

    public DeckAudio Audio()
    {
        lock (_gate)
        {
            var devices = new List<DeckDevice>();
            var sessions = new List<DeckSession>();
            var defaults = new Dictionary<string, string>();
            try
            {
                using var en = new MMDeviceEnumerator();
                foreach (var flow in new[] { DataFlow.Render, DataFlow.Capture })
                {
                    string? defaultId = null;
                    for (var role = 0; role < 3; role++)
                    {
                        try { using var current = en.GetDefaultAudioEndpoint(flow, (Role)role);
                            defaults[$"{(flow == DataFlow.Render ? "output" : "input")}:{role}"] = current.ID;
                            if (role == 1) defaultId = current.ID;
                        } catch { }
                    }
                    using var all = en.EnumerateAudioEndPoints(flow, DeviceState.Active);
                    foreach (var d in all)
                    using (d)
                    {
                        try
                        {
                            var volume = d.AudioEndpointVolume;
                            devices.Add(new(d.ID, d.FriendlyName, flow == DataFlow.Render ? "output" : "input", d.ID == defaultId,
                                (int)Math.Round(volume.MasterVolumeLevelScalar * 100), volume.Mute,
                                d.AudioMeterInformation.MasterPeakValue, volume.Channels.Count, true,
                                Enumerable.Range(0, volume.Channels.Count).Select(i => (int)Math.Round(volume.Channels[i].VolumeLevelScalar * 100)).ToArray()));
                            if (flow != DataFlow.Render) continue;
                            var list = d.AudioSessionManager.Sessions;
                            for (var i = 0; i < list.Count; i++)
                            using (var s = list[i])
                            {
                                try
                                {
                                    var pid = (int)s.GetProcessID;
                                    if (s.State == AudioSessionState.AudioSessionStateExpired) continue;
                                    var names = ProcessName(pid);
                                    var name = pid == 0 ? "System sounds" : string.IsNullOrWhiteSpace(s.DisplayName) || s.DisplayName.StartsWith('@') ? names.Friendly : s.DisplayName;
                                    sessions.Add(new(s.GetSessionInstanceIdentifier, name, pid, d.ID,
                                        (int)Math.Round(s.SimpleAudioVolume.Volume * 100), s.SimpleAudioVolume.Mute,
                                        s.AudioMeterInformation.MasterPeakValue, names.Raw,
                                        s.State == AudioSessionState.AudioSessionStateActive));
                                }
                                catch (COMException) { /* A session can end during enumeration; keep the other sessions. */ }
                            }
                        }
                        catch (Exception ex) when (ex is COMException or NotSupportedException or InvalidOperationException) { }
                    }
                }
                return new(true, null, devices, sessions, defaults);
            }
            catch { return new(false, "Windows audio is unavailable", devices, sessions); }
        }
    }

    private static (string Raw, string Friendly) ProcessName(int pid)
    {
        if (pid == 0) return ("System sounds", "System sounds");
        try
        {
            using var p = Process.GetProcessById(pid);
            var processName = p.ProcessName;
            // a service process may refuse its start time to an agent that isn't elevated: show its name, uncached
            long started;
            try { started = p.StartTime.ToUniversalTime().Ticks; } catch { return (processName, processName); }
            var key = (pid, started);
            if (ProcessNames.TryGetValue(key, out var cached)) return cached;

            // Packaged desktop apps often expose a helper executable to Core Audio (for example DCv2.exe),
            // while Windows' own mixer shows the package's friendly display name (for example MSI Center).
            var packageName = PackageDisplayName(p);
            if (UsefulName(packageName, processName)) return Cache(key, processName, packageName!);

            try
            {
                var path = new char[32768];
                uint length = (uint)path.Length;
                if (QueryFullProcessImageName(p.Handle, 0, path, ref length) && length > 0)
                {
                    var version = FileVersionInfo.GetVersionInfo(new string(path, 0, (int)length));
                    if (UsefulName(version.FileDescription, processName)) return Cache(key, processName, version.FileDescription!);
                    if (UsefulName(version.ProductName, processName)) return Cache(key, processName, version.ProductName!);
                }
            }
            catch { /* Protected processes may not expose their executable metadata. */ }
            return Cache(key, processName, processName);
        }
        catch { return ("", "Application"); }
    }

    private static (string Raw, string Friendly) Cache((int Pid, long Started) key, string raw, string friendly)
    {
        if (ProcessNames.Count > 1024) ProcessNames.Clear();
        return ProcessNames.GetOrAdd(key, (raw, friendly));
    }

    private static bool UsefulName(string? value, string processName)
    {
        if (string.IsNullOrWhiteSpace(value) || value.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase)) return false;
        var candidate = value.Trim();
        return !candidate.Equals(processName, StringComparison.OrdinalIgnoreCase)
            && !candidate.Equals(processName + ".exe", StringComparison.OrdinalIgnoreCase);
    }

    private static string? PackageDisplayName(Process process)
    {
        const int noPackage = 15700;
        try
        {
            uint length = 0;
            var result = GetPackageFullName(process.Handle, ref length, null);
            if (result == noPackage || length == 0) return null;
            var name = new char[length];
            if (GetPackageFullName(process.Handle, ref length, name) != 0) return null;
            var fullName = new string(name, 0, Math.Max(0, (int)length - 1));
            return new PackageManager().FindPackageForUser(string.Empty, fullName)?.DisplayName;
        }
        catch { return null; }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetPackageFullName(IntPtr process, ref uint packageFullNameLength,
        [Out] char[]? packageFullName);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool QueryFullProcessImageName(IntPtr process, int flags, [Out] char[] fileName, ref uint size);
    public bool Device(string id, int? volume, bool? muted, int? channel = null)
    {
        lock (_gate)
        {
            using var en = new MMDeviceEnumerator();
            using var d = en.GetDevice(id);
            if (d.State != DeviceState.Active) return false;
            if (volume is { } v)
            {
                if (v is < 0 or > 100) return false;
                if (channel is { } c)
                {
                    if (c < 0 || c >= d.AudioEndpointVolume.Channels.Count) return false;
                    d.AudioEndpointVolume.Channels[c].VolumeLevelScalar = v / 100f;
                }
                else d.AudioEndpointVolume.MasterVolumeLevelScalar = v / 100f;
            }
            if (muted is { } m) d.AudioEndpointVolume.Mute = m;
            return true;
        }
    }
    public bool Session(string id, int? volume, bool? muted)
    {
        lock (_gate)
        {
            if (volume is < 0 or > 100) return false;
            using var en = new MMDeviceEnumerator();
            using var all = en.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);
            foreach (var d in all)
            using (d)
            {
                var list = d.AudioSessionManager.Sessions;
                for (var i = 0; i < list.Count; i++)
                using (var s = list[i])
                {
                    if (s.GetSessionInstanceIdentifier != id) continue;
                    if (volume is { } v) s.SimpleAudioVolume.Volume = v / 100f;
                    if (muted is { } m) s.SimpleAudioVolume.Mute = m;
                    return true;
                }
            }
            return false;
        }
    }
    public bool DefaultDevice(string id, int? role = null)
    {
        if (!Audio().Devices.Any(d => d.Id == id)) return false;
        var policy = (IPolicyConfig)new PolicyConfig();
        try
        {
            if (role is < 0 or > 2) return false;
            foreach (var selected in role is { } r ? new[] { r } : new[] { 0, 1, 2 })
                Marshal.ThrowExceptionForHR(policy.SetDefaultEndpoint(id, selected));
            var state = Audio();
            var direction = state.Devices.First(d => d.Id == id).Direction;
            return (role is { } selectedRole ? new[] { selectedRole } : new[] { 0, 1, 2 })
                .All(r => state.Defaults?.GetValueOrDefault($"{direction}:{r}") == id);
        }
        finally { Marshal.ReleaseComObject(policy); }
    }

    public async Task<IReadOnlyList<DeckMedia>> Media(CancellationToken ct)
    {
        _media ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        var currentSession = _media.GetCurrentSession();
        var result = new List<(DeckMedia Item, bool IsCurrent)>();
        foreach (var session in _media.GetSessions())
        {
            ct.ThrowIfCancellationRequested();
            var properties = await session.TryGetMediaPropertiesAsync();
            var info = session.GetPlaybackInfo();
            var timeline = session.GetTimelineProperties();
            var duration = Math.Max(0, (long)(timeline.EndTime - timeline.StartTime).TotalMilliseconds);
            var position = (long)(timeline.Position - timeline.StartTime).TotalMilliseconds;
            if (info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                position += (long)Math.Max(0, (DateTimeOffset.UtcNow - timeline.LastUpdatedTime).TotalMilliseconds);
            var name = session.SourceAppUserModelId;
            if (name.Contains("Spotify", StringComparison.OrdinalIgnoreCase)) name = "Spotify";
            else if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = Path.GetFileNameWithoutExtension(name);
            result.Add((new(session.SourceAppUserModelId, name, properties.Title,
                info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing,
                Math.Clamp(position, 0, duration), duration,
                info.Controls.IsPlaybackPositionEnabled, info.Controls.IsShuffleEnabled, info.Controls.IsRepeatEnabled,
                info.IsShuffleActive ?? false, info.AutoRepeatMode?.ToString() ?? "None"),
                ReferenceEquals(session, currentSession)));
        }
        return result.OrderByDescending(x => x.IsCurrent).Select(x => x.Item).ToArray();
    }
    public async Task<(bool Ok, bool WasPlaying)> MediaActionWithState(string id, string action, long value, CancellationToken ct)
    {
        _media ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        var cur = _media.GetCurrentSession();
        var s = (cur?.SourceAppUserModelId == id ? cur : null) ?? _media.GetSessions().FirstOrDefault(x => x.SourceAppUserModelId == id);
        if (s is null) return (false, false);
        ct.ThrowIfCancellationRequested();
        var wasPlaying = action == "playpause"
            && s.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
        var ok = action switch
        {
            "playpause" => await s.TryTogglePlayPauseAsync(), "next" => await s.TrySkipNextAsync(),
            "prev" => await s.TrySkipPreviousAsync(), "pause" => await s.TryPauseAsync(),
            "seek" when s.GetPlaybackInfo().Controls.IsPlaybackPositionEnabled && value >= 0
                && value <= (s.GetTimelineProperties().EndTime - s.GetTimelineProperties().StartTime).TotalMilliseconds =>
                    await s.TryChangePlaybackPositionAsync(s.GetTimelineProperties().StartTime.Ticks + TimeSpan.FromMilliseconds(value).Ticks),
            "shuffle" when s.GetPlaybackInfo().Controls.IsShuffleEnabled => await s.TryChangeShuffleActiveAsync(value != 0),
            "repeat" when s.GetPlaybackInfo().Controls.IsRepeatEnabled && value is >= 0 and <= 2 =>
                await s.TryChangeAutoRepeatModeAsync((MediaPlaybackAutoRepeatMode)value),
            _ => false,
        };
        return (ok, wasPlaying);
    }
    public async Task<bool> MediaAction(string id, string action, long value, CancellationToken ct) =>
        (await MediaActionWithState(id, action, value, ct)).Ok;

    public async Task<bool> PauseCurrentMedia(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (mediaMonitor is not null) return await mediaMonitor.PauseAsync();
        _media ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        var s = _media.GetCurrentSession();
        if (s is null || s.GetPlaybackInfo().PlaybackStatus != GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
            return false;
        ct.ThrowIfCancellationRequested();
        return await s.TryPauseAsync();
    }

    public void Play(string id, string file, string? device, int volume)
    {
        StopSound(id);
        if (!string.IsNullOrWhiteSpace(device))
        {
            using var checkEn = new MMDeviceEnumerator();
            using var checkDev = checkEn.GetDevice(device);
            if (checkDev.State != DeviceState.Active)
                throw new InvalidOperationException("Selected audio output device is unavailable");
        }
        WaveStream? reader = null;
        HlsPlayer.Handle? hls = null;
        HlsPlayer.Handle? ownHls = null;
        try
        {
            if (Uri.TryCreate(file, UriKind.Absolute, out var url) && url.Scheme is "http" or "https")
            {
                void OnHlsStopped() { lock (_gate) if (_hls.TryGetValue(id, out var cur) && ReferenceEquals(cur, ownHls)) StopSound(id); }
                if (HlsPlaylist.IsHlsUrl(url))
                    hls = ownHls = HlsPlayer.Open(url, device, volume, OnHlsStopped, log);
                else
                {
                    try
                    {
                        var mf = new MediaFoundationReader(file);
                        try { reader = new WaveChannel32(mf, Math.Clamp(volume, 0, 100) / 100f, 0) { PadWithZeroes = false }; }
                        catch { mf.Dispose(); throw; }
                    }
                    catch when (HlsPlaylist.ProbeManifest(url))
                    {
                        hls = ownHls = HlsPlayer.Open(url, device, volume, OnHlsStopped, log);
                    }
                }
            }
            else reader = new AudioFileReader(file) { Volume = Math.Clamp(volume, 0, 100) / 100f };
        }
        catch { hls?.Dispose(); reader?.Dispose(); throw; }

        lock (_gate)
        {
            StopSound(id);
            if (hls is not null)
            {
                _hls[id] = hls;
                if (hls.IsStopped)
                {
                    _hls.Remove(id);
                    hls.Dispose();
                    throw new InvalidOperationException("HLS playback failed");
                }
                return;
            }
            MMDevice? output = null;
            WasapiPlayer? player = null;
            try
            {
                using var en = new MMDeviceEnumerator();
                output = string.IsNullOrWhiteSpace(device)
                    ? en.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia)
                    : en.GetDevice(device);
                player = new WasapiPlayerBuilder().WithDevice(output).WithSharedMode().WithLatency(100).Build();
                player.Init(reader!); _sounds[id] = (player, reader!, output);
                var own = player;
                player.PlaybackStopped += (_, _) => _ = Task.Run(() =>
                {
                    var ended = false;
                    lock (_gate)
                        if (_sounds.TryGetValue(id, out var sound) && ReferenceEquals(sound.Output, own))
                        {
                            StopSound(id);
                            ended = true;
                        }
                    if (ended) SoundStopped?.Invoke(id);
                });
                player.Play();
            }
            catch { _sounds.Remove(id); player?.Dispose(); reader?.Dispose(); output?.Dispose(); throw; }
        }
    }
    public void StopSound(string? id)
    {
        lock (_gate)
        {
            foreach (var key in _sounds.Keys.Where(k => id is null || k == id).ToArray())
            {
                var sound = _sounds[key]; _sounds.Remove(key);
                sound.Output.Stop(); sound.Output.Dispose(); sound.Reader.Dispose(); sound.Device.Dispose();
            }
            foreach (var key in _hls.Keys.Where(k => id is null || k == id).ToArray())
            {
                var hls = _hls[key]; _hls.Remove(key);
                hls.Dispose();
            }
        }
    }
    public IReadOnlyList<DeckItem> MidiPorts() => Enumerable.Range(0, MidiOut.NumberOfDevices)
        .Select(i => new DeckItem(i.ToString(), MidiOut.DeviceInfo(i).ProductName, "midi")).ToArray();
    public void Midi(int port, string message, int value)
    {
        if (port < 0 || port >= MidiOut.NumberOfDevices) throw new ArgumentOutOfRangeException(nameof(port));
        using var output = new MidiOut(port);
        var packed = DeckMidi.Parse(message, value);
        output.Send(packed);
        if ((packed & 0xF0) == 0x90 && (packed >> 16 & 127) > 0)
        {
            // Pads are momentary: never leave a note sounding after a lost phone connection.
            try { Thread.Sleep(120); }
            finally { output.Send((packed & 0xFF0F) | 0x80); }
        }
    }

    public IAsyncEnumerable<DeckAudioPacket> Listen(CancellationToken ct) => Listen("", ct);

    /// <summary>The chosen playback device, only while it is an active output: a recording device is never captured.</summary>
    private static MMDevice OutputToListen(string id)
    {
        using var devices = new MMDeviceEnumerator();
        MMDevice? device = null;
        try
        {
            device = devices.GetDevice(id);
            if (device.DataFlow == DataFlow.Render && device.State == DeviceState.Active) return device;
        }
        catch (Exception ex) { device?.Dispose(); throw new ListenDeviceUnavailableException(ex); }
        device.Dispose();
        throw new ListenDeviceUnavailableException();
    }

    public async IAsyncEnumerable<DeckAudioPacket> Listen(string? device, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        var queue = Channel.CreateBounded<DeckAudioPacket>(new BoundedChannelOptions(12) { FullMode = BoundedChannelFullMode.DropOldest });
        using var chosen = string.IsNullOrEmpty(device) ? null : OutputToListen(device);
        using var capture = ListenStartup.Step(device, () =>
        {
            var builder = new WasapiRecorderBuilder().WithLoopbackCapture();
            if (chosen is not null) builder = builder.WithDevice(chosen);
            return builder.Build();
        });
        var format = capture.WaveFormat;
        var encoding = format is WaveFormatExtensible ext
            ? ext.SubFormat == new Guid("00000003-0000-0010-8000-00aa00389b71") ? "IeeeFloat" : "Pcm"
            : format.Encoding.ToString();
        capture.DataAvailable += (buffer, flags, position, qpc) =>
        {
            if ((flags & AudioClientBufferFlags.Silent) == 0)
                queue.Writer.TryWrite(new(format.SampleRate, format.Channels, format.BitsPerSample, encoding, Convert.ToBase64String(buffer)));
        };
        ListenStartup.Step(device, () => { capture.StartRecording(); return true; });
        try
        {
            var last = Environment.TickCount64;
            while (!ct.IsCancellationRequested)
            {
                while (queue.Reader.TryRead(out var packet)) { last = Environment.TickCount64; yield return packet; }
                if (Environment.TickCount64 - last > 500)
                { last = Environment.TickCount64; yield return new(format.SampleRate, format.Channels, format.BitsPerSample, encoding, null); }
                await Task.Delay(30, ct);
            }
        }
        finally { capture.StopRecording(); }
    }

    public void Dispose() => StopSound(null);

    [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")] private class PolicyConfig;
    [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicyConfig
    {
        void GetMixFormat(); void GetDeviceFormat(); void ResetDeviceFormat(); void SetDeviceFormat();
        void GetProcessingPeriod(); void SetProcessingPeriod(); void GetShareMode(); void SetShareMode();
        void GetPropertyValue(); void SetPropertyValue();
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
    }
}
#endif
