namespace PhoneBox.Agent;

/// <summary>Writes logs to %LOCALAPPDATA%\PhoneBox\agent.log (the agent has no console window).</summary>
public sealed class FileLoggerProvider : ILoggerProvider
{
    public static readonly string LogPath = AppPaths.LogPath;

    private readonly StreamWriter _writer;
    private readonly Lock _lock = new();
    private bool _disposed;
    // stack traces already written, by the exception's type and the frame it was thrown from: the host logs one failure
    // two or three times in a row, and an error that repeats (a request failing each time) is traced once per run (#1008)
    private readonly HashSet<string> _traced = [];
    private const int MaxTraced = 64;

    public FileLoggerProvider() : this(LogPath) { }

    internal FileLoggerProvider(string logPath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(logPath)!);
        var fi = new FileInfo(logPath);
        var append = !(fi.Exists && fi.Length > 2 * 1024 * 1024); // start over once it exceeds 2 MB
        _writer = new StreamWriter(new FileStream(logPath, append ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.ReadWrite))
        { AutoFlush = true };
    }

    public ILogger CreateLogger(string category) => new FileLogger(this, category);

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed) return;
            _disposed = true;
            _writer.Dispose();
        }
    }

    private void Write(string line)
    {
        lock (_lock)
            if (!_disposed) _writer.WriteLine(line);
    }

    /// <summary>
    /// What a line says about its exception: the type and message, and from Error up the stack trace too (the failed
    /// background service in #1008 left only its message), once per type and throwing frame and for at most
    /// <see cref="MaxTraced"/> of them, so a repeating error cannot fill the log with traces.
    /// </summary>
    internal string Describe(LogLevel level, Exception ex)
    {
        var brief = $"{ex.GetType().Name}: {ex.Message}";
        if (level < LogLevel.Error) return brief;
        var key = ex.GetType().FullName + " " + (ex.StackTrace ?? "").Split('\n', 2)[0];
        lock (_lock)
        {
            if (_traced.Contains(key)) return brief + " (stack trace logged before)";
            if (_traced.Count >= MaxTraced) return brief;
            _traced.Add(key);
        }
        return ex.ToString();
    }

    private sealed class FileLogger(FileLoggerProvider owner, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel level) =>
            level >= (category.StartsWith("Microsoft", StringComparison.Ordinal) ? LogLevel.Warning : LogLevel.Information);

        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? ex, Func<TState, Exception?, string> fmt)
        {
            if (!IsEnabled(level)) return;
            var cat = category[(category.LastIndexOf('.') + 1)..];
            owner.Write($"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {level.ToString()[..4].ToLowerInvariant()} {cat}: {fmt(state, ex)}{(ex is null ? "" : " | " + owner.Describe(level, ex))}");
        }
    }
}
