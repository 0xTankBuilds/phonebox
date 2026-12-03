using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PhoneBox.Agent;

/// <param name="Kind">headphones, mouse, keyboard, controller, laptop or other (for the icon).</param>
public sealed record DeviceBattery(string Name, int Level, string Kind, bool? Charging);

/// <summary>
/// Battery levels of wireless devices: headphones, mice, keyboards, controllers (and a laptop's own battery on Linux).
///  - Windows: Bluetooth battery property via SetupAPI (what Settings › Bluetooth shows), Razer USB HID devices and,
///    when turned on in Settings, Corsair ones.
///  - Linux: UPower (BlueZ devices, Logitech receivers, the laptop battery).
///  - macOS: ioreg (Magic Mouse / Keyboard / Trackpad) and system_profiler (AirPods and other headphones).
/// Read every 20 seconds (a minute on macOS, where system_profiler is slow), only while a phone shows the widget.
/// </summary>
public sealed partial class BatteryMonitor(ILogger<BatteryMonitor> log, ConfigStore? config = null) : BackgroundService
{
    private const long NoRequest = long.MinValue;
    internal const long ActiveRefreshIntervalMs = 20_000;
    /// <summary>macOS reads headphones with system_profiler, which takes seconds of CPU: keep it at once a minute.</summary>
    internal const long MacRefreshIntervalMs = 60_000;
    internal static long RefreshIntervalMs(bool macOS) => macOS ? MacRefreshIntervalMs : ActiveRefreshIntervalMs;
    private volatile IReadOnlyList<DeviceBattery> _devices = [];
#if WINDOWS
    private readonly object _publishLock = new();
    private IReadOnlyList<DeviceBattery> _btDevices = [];
    private IReadOnlyList<DeviceBattery> _razerDevices = [];
    private IReadOnlyList<DeviceBattery> _corsairDevices = [];
    private Task? _razerTask;
    private Task? _corsairTask;
#endif
    private long _lastRequest = NoRequest;
    private long? _readAt;

    /// <summary>Corsair devices are asked only when Settings says so: reading them sends requests over USB.</summary>
    internal bool CorsairEnabled => config?.Get().Batteries.Corsair == true;

    public IReadOnlyList<DeviceBattery> Snapshot()
    {
        Interlocked.Exchange(ref _lastRequest, Environment.TickCount64);
        return _devices;
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var lastRequest = Interlocked.Read(ref _lastRequest);
            var now = Environment.TickCount64;
            var wanted = lastRequest != NoRequest && now - lastRequest < 120_000;
            if (wanted && (_readAt is null || now - _readAt.Value > RefreshIntervalMs(OperatingSystem.IsMacOS())))
            {
                _readAt = now;
#if WINDOWS
                try
                {
                    var bt = await Task.Run(Windows, ct);
                    lock (_publishLock)
                    {
                        _btDevices = bt;
                        PublishWindowsDevices();
                    }
                }
                catch (Exception ex) { log.LogDebug("batteries: {Msg}", ex.Message); }

                if (_razerTask is null || _razerTask.IsCompleted)
                {
                    _razerTask = Task.Run(() =>
                    {
                        var (razer, error) = WindowsRazer();
                        if (error is not null) log.LogDebug("batteries (razer): {Msg}", error);
                        lock (_publishLock)
                        {
                            _razerDevices = razer;
                            PublishWindowsDevices();
                        }
                    }, ct);
                }

                if (!CorsairEnabled)
                {
                    lock (_publishLock)
                    {
                        _corsairDevices = [];
                        PublishWindowsDevices();
                    }
                }
                else if (_corsairTask is null || _corsairTask.IsCompleted)
                {
                    _corsairTask = Task.Run(() =>
                    {
                        var (corsair, error) = WindowsCorsair();
                        if (error is not null) log.LogDebug("batteries (corsair): {Msg}", error);
                        lock (_publishLock)
                        {
                            // turned off while the devices were read: nothing of it is shown
                            _corsairDevices = CorsairEnabled ? corsair : [];
                            PublishWindowsDevices();
                        }
                    }, ct);
                }
#else
                try { _devices = await Task.Run(Read, ct); }
                catch (Exception ex) { log.LogDebug("batteries: {Msg}", ex.Message); }
#endif
            }
            await Task.Delay(1000, ct);
        }
    }

    private static List<DeviceBattery> SortDevices(IEnumerable<DeviceBattery> list)
        => list.OrderBy(d => d.Kind == "laptop" ? 1 : 0).ThenBy(d => d.Name).ToList();

#if WINDOWS
    // Called under _publishLock. The merge matches by name, so it serves every USB source.
    private void PublishWindowsDevices()
        => _devices = SortDevices(MergeRazerIntoBluetooth(_btDevices, _razerDevices.Concat(_corsairDevices)));
#endif

#if !WINDOWS
    private static IReadOnlyList<DeviceBattery> Read()
        => SortDevices(OperatingSystem.IsMacOS() ? MacOs() : Linux());
#endif

    /// <summary>Guesses the kind of device from its name.</summary>
    public static string KindOf(string name)
    {
        var n = name.ToLowerInvariant();
        if (System.Text.RegularExpressions.Regex.IsMatch(n, @"buds|airpods|headphone|headset|earbud|earphone|\bwh-|\bwf-|jabra|bose|beats|sennheiser|soundcore|\bqc\d|xm\d|arctis|hyperx cloud|blackshark|barracuda|kraken|nari|kaira|opus")) return "headphones";
        if (System.Text.RegularExpressions.Regex.IsMatch(n, @"mouse|mx master|mx anywhere|pebble|trackball|trackpad|\bm\d{3}\b|g\d{3} |basilisk|viper|deathadder|naga|orochi|cobra|lancehead|mamba")) return "mouse";
        if (System.Text.RegularExpressions.Regex.IsMatch(n, @"keyboard|keys|\bk\d{3}\b|slim|craft|magic keyboard|blackwidow|huntsman|deathstalker|ornata|tartarus")) return "keyboard";
        if (System.Text.RegularExpressions.Regex.IsMatch(n, @"controller|gamepad|xbox|dualsense|dualshock|joy-con|8bitdo")) return "controller";
        if (System.Text.RegularExpressions.Regex.IsMatch(n, @"pencil|stylus|pen\b")) return "pen";
        return "other";
    }

    internal static bool IncludeWindowsBatteryDevice(bool hasConnectedProperty, ReadOnlySpan<byte> value)
        => !hasConnectedProperty || value.Length == 0 || value[0] != 0;

    internal static string WindowsInstanceId(ReadOnlySpan<char> buffer)
    {
        var end = buffer.IndexOf('\0');
        return new string(end < 0 ? buffer : buffer[..end]);
    }

    internal sealed record BluetoothBatteryNode(string Id, bool? Connected, string? Name = null, int? Level = null);

    [GeneratedRegex(@"^(?:BTH(?:ENUM|LE)\\DEV_|BTHENUM\\[^\\]+\\[^\\]*&)([0-9A-F]{12})(?:_C[0-9A-F]{8}(?=$)|(?=\\|$))",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BluetoothAddressPattern();

    internal static List<DeviceBattery> WindowsBluetoothBatteries(IEnumerable<BluetoothBatteryNode> nodes)
    {
        var devices = nodes.Select(node =>
            (Node: node, Address: BluetoothAddressPattern().Match(node.Id).Groups[1].Value)).ToList();
        // The connected node of a classic Bluetooth device may have no battery reading of its own.
        var connected = devices.Where(d => d.Node.Connected == true && d.Address.Length > 0)
            .Select(d => d.Address).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var readings = devices.Where(d => d.Node.Level is >= 0 and <= 100
                && (d.Node.Connected != false || connected.Contains(d.Address)))
            .GroupBy(d => d.Address.Length == 0 ? d.Node.Id : d.Address, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.OrderByDescending(d => d.Node.Connected == true)
                .ThenByDescending(d => KindOf(d.Node.Name ?? "") != "other")
                .ThenByDescending(d => !string.IsNullOrWhiteSpace(d.Node.Name)).First())
            .Select(d => (Name: d.Node.Name ?? "Bluetooth device", Level: d.Node.Level!.Value, d.Address)).ToList();

        return readings.Select(d =>
        {
            // The same model can be paired more than once. Show the address suffix in that case only.
            var duplicate = readings.Count(x => string.Equals(x.Name, d.Name, StringComparison.OrdinalIgnoreCase)) > 1;
            var name = duplicate && d.Address.Length > 0 ? $"{d.Name} ({d.Address[^4..]})" : d.Name;
            return new DeviceBattery(name, d.Level, KindOf(d.Name), null);
        }).ToList();
    }

#if WINDOWS
    // ---------------------------------------------------------------- Windows
    private static List<DeviceBattery> Windows()
    {
        var found = new List<BluetoothBatteryNode>();
        var battery = new DEVPROPKEY { fmtid = new Guid("104EA319-6EE2-4701-BD47-8DDBF425BBE5"), pid = 2 };
        var friendly = new DEVPROPKEY { fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), pid = 14 };
        var connected = new DEVPROPKEY { fmtid = new Guid("83DA6326-97A6-4088-9453-A1923F573B29"), pid = 15 };
        var set = SetupDiGetClassDevsW(IntPtr.Zero, null, IntPtr.Zero, 0x2 | 0x4); // DIGCF_PRESENT | DIGCF_ALLCLASSES
        if (set == IntPtr.Zero || set == new IntPtr(-1)) return [];
        try
        {
            var data = new SP_DEVINFO_DATA { cbSize = (uint)Marshal.SizeOf<SP_DEVINFO_DATA>() };
            var buf = new byte[1024];
            var idBuf = new char[512];
            for (uint i = 0; SetupDiEnumDeviceInfo(set, i, ref data); i++)
            {
                if (!SetupDiGetDeviceInstanceIdW(set, ref data, idBuf, idBuf.Length, out _)) continue;
                var id = WindowsInstanceId(idBuf);
                if (!id.StartsWith("BTH", StringComparison.OrdinalIgnoreCase)) continue;
                var hasConnected = SetupDiGetDevicePropertyW(set, ref data, ref connected, out _, buf, (uint)buf.Length, out var connectedSize, 0);
                bool? isConnected = hasConnected && connectedSize > 0 ? IncludeWindowsBatteryDevice(true, buf.AsSpan(0, 1)) : null;
                if (!SetupDiGetDevicePropertyW(set, ref data, ref battery, out _, buf, (uint)buf.Length, out var size, 0) || size < 1)
                {
                    if (isConnected == true) found.Add(new BluetoothBatteryNode(id, true));
                    continue;
                }
                int level = buf[0];
                var name = SetupDiGetDevicePropertyW(set, ref data, ref friendly, out _, buf, (uint)buf.Length, out size, 0)
                    ? System.Text.Encoding.Unicode.GetString(buf, 0, (int)size).TrimEnd('\0') : null;
                found.Add(new BluetoothBatteryNode(id, isConnected, name, level));
            }
        }
        finally { SetupDiDestroyDeviceInfoList(set); }

        return WindowsBluetoothBatteries(found);
    }

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] private static extern IntPtr SetupDiGetClassDevsW(IntPtr guid, string? enumerator, IntPtr parent, uint flags);
    [DllImport("setupapi.dll")] private static extern bool SetupDiEnumDeviceInfo(IntPtr set, uint index, ref SP_DEVINFO_DATA data);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] private static extern bool SetupDiGetDeviceInstanceIdW(IntPtr set, ref SP_DEVINFO_DATA data, char[] id, int size, out int required);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] private static extern bool SetupDiGetDevicePropertyW(IntPtr set, ref SP_DEVINFO_DATA data, ref DEVPROPKEY key, out uint type, byte[] buffer, uint size, out uint required, uint flags);
    [DllImport("setupapi.dll")] private static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
    [StructLayout(LayoutKind.Sequential)] private struct SP_DEVINFO_DATA { public uint cbSize; public Guid ClassGuid; public uint DevInst; public IntPtr Reserved; }
    [StructLayout(LayoutKind.Sequential)] private struct DEVPROPKEY { public Guid fmtid; public uint pid; }

#else
    // ---------------------------------------------------------------- Linux
    private static List<DeviceBattery> Linux()
    {
        var list = new List<DeviceBattery>();
        foreach (var path in (Sh.Run("upower", "-e") ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (path.EndsWith("DisplayDevice") || path.Contains("line_power")) continue;
            if (LinuxDevice(path, Sh.Run("upower", "-i", path) ?? "") is { } device) list.Add(device);
        }
        return list;
    }

    /// <summary>
    /// One device from `upower -i`. UPower names the device in its own type line (battery, mouse, keyboard, …), and
    /// that is the kind: the path prefix is not, because a Logitech mouse on a receiver is listed as
    /// battery_hidpp_battery_0.
    /// </summary>
    internal static DeviceBattery? LinuxDevice(string path, string info)
    {
        string? Field(string key) => info.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith(key + ":"))?[(key.Length + 1)..].Trim();
        if (!int.TryParse(Field("percentage")?.TrimEnd('%').Split(',', '.')[0], out var level)) return null;
        if (Field("present") == "no") return null;
        var file = Path.GetFileName(path);
        var model = Field("model") is { Length: > 0 } m ? m : null;
        // Only a UPower too old to print a type line leaves the path to guess: a type line saying "unknown", or one
        // with no icon of its own, must not end up on the path, where battery_ means the laptop.
        var kind = UpowerType(info) is { } type ? UpowerKind(type) : PathKind(file);
        // UPower calls a peripheral's battery "battery" as well: only a device it also supplies power to is this laptop's
        // own battery, so a mouse behind a receiver never borrows the laptop's name and icon.
        if (kind == "laptop" && Field("power supply") == "no") kind = "other";
        // A type with no icon of its own still leaves the name to tell: a "bluetooth-generic" MX Keys is a keyboard.
        if (kind is null or "other") kind = KindOf(model ?? file);
        var name = kind == "laptop" ? "This laptop" : model ?? file;
        var state = Field("state");
        return new DeviceBattery(name, Math.Clamp(level, 0, 100), kind, state is null ? null : state is "charging" or "fully-charged");
    }

    /// <summary>The type line of `upower -i`: two spaces of indentation and no colon ("mouse", "battery", …).</summary>
    internal static string? UpowerType(string info) => info.Split('\n')
        .Select(l => l.TrimEnd())
        .FirstOrDefault(l => l.StartsWith("  ") && !l.StartsWith("   ") && l.Trim() is { Length: > 0 } t && !t.Contains(':'))?.Trim();

    /// <summary>UPower's own kinds as the widget's kinds; "unknown" stays null so the device's name can tell.</summary>
    internal static string? UpowerKind(string type) => type switch
    {
        // "computer" is a paired computer, not this machine's own battery: that is what "battery" means.
        "battery" => "laptop",
        "touchpad" => "mouse", // the widget has no trackpad icon, and a trackpad answers to the same tap
        "headset" or "headphones" => "headphones",
        "gaming-input" => "controller",
        "tablet" => "pen",
        "mouse" or "keyboard" or "pen" or "phone" => type, // the widget has an icon for each of these
        "unknown" => null, // UPower does not know it: the model name ("G502 … Gaming Mouse") still can
        _ => "other", // no icon of its own, but still not the laptop: LinuxDevice still asks the name
    };

    /// <summary>The kind a device path implies, for a UPower too old to print a type line.</summary>
    private static string? PathKind(string file)
        => file.StartsWith("battery_") ? "laptop" : file.StartsWith("mouse_") ? "mouse" : file.StartsWith("keyboard_") ? "keyboard"
            : file.StartsWith("headset_") || file.StartsWith("headphones_") ? "headphones" : file.StartsWith("gaming_input_") ? "controller" : null;

    // ---------------------------------------------------------------- macOS
    private static List<DeviceBattery> MacOs()
    {
        var list = new List<DeviceBattery>();
        // Magic Mouse / Keyboard / Trackpad and other HID devices that report BatteryPercent
        var io = Sh.Run("ioreg", "-r", "-l", "-k", "BatteryPercent") ?? "";
        string? product = null;
        foreach (var raw in io.Split('\n'))
        {
            var line = raw.Trim();
            var p = System.Text.RegularExpressions.Regex.Match(line, "\"Product\" = \"(.+)\"");
            if (p.Success) product = p.Groups[1].Value;
            var b = System.Text.RegularExpressions.Regex.Match(line, "\"BatteryPercent\" = (\\d+)");
            if (b.Success && product is not null) { list.Add(new DeviceBattery(product, int.Parse(b.Groups[1].Value), KindOf(product), null)); product = null; }
        }
        // AirPods and other headphones: system_profiler lists their battery levels
        try
        {
            var json = Sh.RunWithTimeout(8000, "system_profiler", "SPBluetoothDataType", "-json");
            if (json is not null)
            {
                using var doc = JsonDocument.Parse(json);
                AddMacBluetoothBatteries(doc.RootElement, list);
            }
        }
        catch { }
        return list;
    }

    internal static void AddMacBluetoothBatteries(JsonElement root, List<DeviceBattery> list)
    {
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("SPBluetoothDataType", out var sections) || sections.ValueKind != JsonValueKind.Array) return;

        foreach (var section in sections.EnumerateArray())
        {
            if (section.ValueKind != JsonValueKind.Object ||
                !section.TryGetProperty("device_connected", out var connected) || connected.ValueKind != JsonValueKind.Array) continue;

            foreach (var device in connected.EnumerateArray())
            {
                if (device.ValueKind != JsonValueKind.Object) continue;
                foreach (var prop in device.EnumerateObject())
                {
                    if (prop.Value.ValueKind != JsonValueKind.Object) continue;
                    int? Level(string key) => prop.Value.TryGetProperty(key, out var value) &&
                        value.ValueKind == JsonValueKind.String && int.TryParse(value.GetString()?.TrimEnd('%'), out var level) ? level : null;

                    var levels = new[] { Level("device_batteryLevelLeft"), Level("device_batteryLevelRight"), Level("device_batteryLevelMain") }.Where(x => x is not null).ToList();
                    if (levels.Count == 0 || list.Any(d => d.Name == prop.Name)) continue;
                    var kind = KindOf(prop.Name);
                    list.Add(new DeviceBattery(prop.Name, levels.Min()!.Value, kind is "other" ? "headphones" : kind, null));
                }
            }
        }
    }
#endif
}
