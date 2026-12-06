using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using PhoneBox.Agent;
using Xunit;

public sealed class VibeSessionTests : IDisposable
{
    private const string SessionId = "abc123def456";
    private readonly string _root = Path.Combine(Path.GetTempPath(), "pb-vibe-" + Guid.NewGuid());
    private string SessionLogRoot => Path.Combine(_root, "logs", "session");
    private readonly SessionMonitor _monitor = new(NullLogger<SessionMonitor>.Instance);

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    [Fact]
    public void RecentVibeSessionReportsProjectModelTokensAndStatus()
    {
        var unifiedDir = Path.Combine(_root, "logs", "session", "unified", SessionId);
        Directory.CreateDirectory(unifiedDir);
        var activeDir = Path.Combine(_root, "logs", "session", "active");
        Directory.CreateDirectory(activeDir);

        WriteJson(Path.Combine(unifiedDir, "listing-summary.json"), ListingSummary());
        WriteJson(Path.Combine(activeDir, $"{SessionId}.lock.json"), ActiveLock());

        var session = Assert.Single(_monitor.ReadVibe(SessionLogRoot, isAlive: _ => true));
        Assert.Equal("vibe:" + SessionId, session.Id);
        Assert.Equal("vibe", session.Tool);
        Assert.Equal("phonebox-" + SessionId[..6], session.Name);
        Assert.Equal("phonebox", session.Project);
        Assert.Equal("busy", session.Status);
        Assert.Equal("mistral-large-4-0", session.Model);
        Assert.Equal("medium", session.Effort);
        Assert.Equal(1000, session.TotalTokens);
        Assert.Equal(700, session.InputTokens);
        Assert.Equal(300, session.OutputTokens);
        Assert.Equal(50, session.CachedInputTokens);
        Assert.Equal(128000, session.ContextWindow);
        Assert.Equal(4242, session.Pid);
        Assert.Null(session.Title);
        var json = JsonSerializer.Serialize(session);
        Assert.DoesNotContain("preview", json);
        Assert.DoesNotContain("journal", json);
        Assert.DoesNotContain("tool-results", json);
        Assert.DoesNotContain("SECRET", json);
    }

    [Fact]
    public void VibeSessionWithoutLockIsIdle()
    {
        var unifiedDir = Path.Combine(_root, "logs", "session", "unified", SessionId);
        Directory.CreateDirectory(unifiedDir);
        var activeDir = Path.Combine(_root, "logs", "session", "active");
        Directory.CreateDirectory(activeDir);

        WriteJson(Path.Combine(unifiedDir, "listing-summary.json"), ListingSummary());

        var session = Assert.Single(_monitor.ReadVibe(SessionLogRoot));
        Assert.Equal("idle", session.Status);
        Assert.Null(session.Pid);
    }

    [Fact]
    public void VibeSessionWithDeadLockProcessIsIdle()
    {
        var unifiedDir = Path.Combine(_root, "logs", "session", "unified", SessionId);
        Directory.CreateDirectory(unifiedDir);
        var activeDir = Path.Combine(_root, "logs", "session", "active");
        Directory.CreateDirectory(activeDir);

        WriteJson(Path.Combine(unifiedDir, "listing-summary.json"), ListingSummary());
        WriteJson(Path.Combine(activeDir, $"{SessionId}.lock.json"), ActiveLock());

        var session = Assert.Single(_monitor.ReadVibe(SessionLogRoot, isAlive: _ => false));
        Assert.Equal("idle", session.Status);
        Assert.Null(session.Pid);
    }

    [Fact]
    public void VibeSessionWithOldUpdatedAtIsIdle()
    {
        var unifiedDir = Path.Combine(_root, "logs", "session", "unified", SessionId);
        Directory.CreateDirectory(unifiedDir);
        var activeDir = Path.Combine(_root, "logs", "session", "active");
        Directory.CreateDirectory(activeDir);

        WriteJson(Path.Combine(unifiedDir, "listing-summary.json"), ListingSummary(updatedAt: 1000));
        WriteJson(Path.Combine(activeDir, $"{SessionId}.lock.json"), ActiveLock());

        // nowMs is far in the future, so the session is not fresh
        var session = Assert.Single(_monitor.ReadVibe(SessionLogRoot, nowMs: 1000 + 181000));
        Assert.Equal("idle", session.Status);
    }

    [Fact]
    public void VibeSessionTitleShownWhenTitlesEnabled()
    {
        var unifiedDir = Path.Combine(_root, "logs", "session", "unified", SessionId);
        Directory.CreateDirectory(unifiedDir);
        var activeDir = Path.Combine(_root, "logs", "session", "active");
        Directory.CreateDirectory(activeDir);

        WriteJson(Path.Combine(unifiedDir, "listing-summary.json"), ListingSummary(title: "My Test Session"));
        WriteJson(Path.Combine(activeDir, $"{SessionId}.lock.json"), ActiveLock());

        var session = Assert.Single(_monitor.ReadVibe(SessionLogRoot, isAlive: _ => true, titles: true));
        Assert.Equal("My Test Session", session.Title);
        Assert.Equal("busy", session.Status);

        var sessionNoTitles = Assert.Single(_monitor.ReadVibe(SessionLogRoot, titles: false));
        Assert.Null(sessionNoTitles.Title);
    }

    [Fact]
    public void ChildSessionIsIgnored()
    {
        var unifiedDir = Path.Combine(_root, "logs", "session", "unified", "child-" + SessionId);
        Directory.CreateDirectory(unifiedDir);
        WriteJson(Path.Combine(unifiedDir, "listing-summary.json"), ListingSummary());

        Assert.Empty(_monitor.ReadVibe(SessionLogRoot));
    }

    [Fact]
    public void VibeSessionWithMetaJsonFallback()
    {
        var unifiedDir = Path.Combine(_root, "logs", "session", "unified", SessionId);
        Directory.CreateDirectory(unifiedDir);
        var activeDir = Path.Combine(_root, "logs", "session", "active");
        Directory.CreateDirectory(activeDir);

        WriteJson(Path.Combine(unifiedDir, "meta.json"), MetaJson());
        WriteJson(Path.Combine(activeDir, $"{SessionId}.lock.json"), ActiveLock());

        var session = Assert.Single(_monitor.ReadVibe(SessionLogRoot, isAlive: _ => true));
        Assert.Equal("vibe:" + SessionId, session.Id);
        Assert.Equal("phonebox", session.Project);
        Assert.Equal("busy", session.Status);
        Assert.Equal("mistral-large-4-0", session.Model);
        // meta.json doesn't have token info, so these should be null
        Assert.Null(session.TotalTokens);
        Assert.Null(session.InputTokens);
        Assert.Null(session.OutputTokens);
        Assert.Null(session.CachedInputTokens);
        Assert.Null(session.ContextWindow);
    }

    [Fact]
    public void OldVibeSessionsAreSkipped()
    {
        var unifiedDir = Path.Combine(_root, "logs", "session", "unified", SessionId);
        Directory.CreateDirectory(unifiedDir);
        var activeDir = Path.Combine(_root, "logs", "session", "active");
        Directory.CreateDirectory(activeDir);

        WriteJson(Path.Combine(unifiedDir, "listing-summary.json"), ListingSummary());
        WriteJson(Path.Combine(activeDir, $"{SessionId}.lock.json"), ActiveLock());

        // Set file write time to 4 hours ago
        var summaryPath = Path.Combine(unifiedDir, "listing-summary.json");
        File.SetLastWriteTimeUtc(summaryPath, DateTime.UtcNow.AddHours(-4));

        Assert.Empty(_monitor.ReadVibe(SessionLogRoot));
    }

    [Fact]
    public void MultipleVibeSessionsSortedNewestFirst()
    {
        var activeDir = Path.Combine(_root, "logs", "session", "active");
        Directory.CreateDirectory(activeDir);

        for (int i = 0; i < 3; i++)
        {
            var id = $"session-{i:D2}";
            var unifiedDir = Path.Combine(_root, "logs", "session", "unified", id);
            Directory.CreateDirectory(unifiedDir);
            WriteJson(Path.Combine(unifiedDir, "listing-summary.json"), ListingSummary(sessionId: id));
            WriteJson(Path.Combine(activeDir, $"{id}.lock.json"), ActiveLock(pid: 1000 + i));
            // Make session-02 the newest
            File.SetLastWriteTimeUtc(Path.Combine(unifiedDir, "listing-summary.json"), DateTime.UtcNow.AddMinutes(-i));
        }

        var sessions = _monitor.ReadVibe(SessionLogRoot).ToList();
        Assert.Equal(3, sessions.Count);
        Assert.Equal("vibe:session-00", sessions[0].Id);
        Assert.Equal("vibe:session-01", sessions[1].Id);
        Assert.Equal("vibe:session-02", sessions[2].Id);
    }

    [Fact]
    public void VibeSessionMaxLimit()
    {
        var activeDir = Path.Combine(_root, "logs", "session", "active");
        Directory.CreateDirectory(activeDir);

        for (int i = 0; i < 60; i++)
        {
            var id = $"session-{i:D3}";
            var unifiedDir = Path.Combine(_root, "logs", "session", "unified", id);
            Directory.CreateDirectory(unifiedDir);
            WriteJson(Path.Combine(unifiedDir, "listing-summary.json"), ListingSummary(sessionId: id));
            WriteJson(Path.Combine(activeDir, $"{id}.lock.json"), ActiveLock(pid: 1000 + i));
        }

        var sessions = _monitor.ReadVibe(SessionLogRoot).ToList();
        Assert.Equal(50, sessions.Count);
    }

    [Fact]
    public void VibeSessionWithHugeListingSummaryIsSkipped()
    {
        var unifiedDir = Path.Combine(_root, "logs", "session", "unified", SessionId);
        Directory.CreateDirectory(unifiedDir);

        // larger than the reader's cap: never parsed whole
        var path = Path.Combine(unifiedDir, "listing-summary.json");
        using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write))
        {
            fs.WriteByte((byte)'{');
            fs.Seek(5L * 1024 * 1024, SeekOrigin.Begin);
            fs.WriteByte((byte)'}');
        }

        Assert.Empty(_monitor.ReadVibe(SessionLogRoot));
    }

    [Fact]
    public void VibeSessionWithMalformedListingSummary()
    {
        var unifiedDir = Path.Combine(_root, "logs", "session", "unified", SessionId);
        Directory.CreateDirectory(unifiedDir);
        Write(Path.Combine(unifiedDir, "listing-summary.json"), "{malformed json");

        Assert.Empty(_monitor.ReadVibe(SessionLogRoot));
    }

    [Fact]
    public void VibeSessionWithoutPreviewInSerializedOutput()
    {
        var unifiedDir = Path.Combine(_root, "logs", "session", "unified", SessionId);
        Directory.CreateDirectory(unifiedDir);
        var activeDir = Path.Combine(_root, "logs", "session", "active");
        Directory.CreateDirectory(activeDir);

        // listing-summary.json always has preview, but we shouldn't expose it
        WriteJson(Path.Combine(unifiedDir, "listing-summary.json"), ListingSummary());
        WriteJson(Path.Combine(activeDir, $"{SessionId}.lock.json"), ActiveLock());

        var session = Assert.Single(_monitor.ReadVibe(SessionLogRoot));
        var json = JsonSerializer.Serialize(session);
        Assert.DoesNotContain("SECRET PREVIEW TEXT", json);
        Assert.DoesNotContain("preview", json);
    }

    [Fact]
    public void VibeSessionCacheClearedWhenDisabled()
    {
        var unifiedDir = Path.Combine(_root, "logs", "session", "unified", SessionId);
        Directory.CreateDirectory(unifiedDir);
        var activeDir = Path.Combine(_root, "logs", "session", "active");
        Directory.CreateDirectory(activeDir);

        WriteJson(Path.Combine(unifiedDir, "listing-summary.json"), ListingSummary());
        WriteJson(Path.Combine(activeDir, $"{SessionId}.lock.json"), ActiveLock());

        var session = Assert.Single(_monitor.ReadVibe(SessionLogRoot));
        Assert.Equal("vibe:" + SessionId, session.Id);

        _monitor.ClearVibeCache();

        // After clearing, should still work
        session = Assert.Single(_monitor.ReadVibe(SessionLogRoot));
        Assert.Equal("vibe:" + SessionId, session.Id);
    }

    [Fact]
    public void VibeSessionWithDefaultHome()
    {
        // Test with default Vibe home (should use ~/.vibe)
        // We'll use a temp directory and override via the method parameter
        var unifiedDir = Path.Combine(_root, "logs", "session", "unified", SessionId);
        Directory.CreateDirectory(unifiedDir);
        var activeDir = Path.Combine(_root, "logs", "session", "active");
        Directory.CreateDirectory(activeDir);

        WriteJson(Path.Combine(unifiedDir, "listing-summary.json"), ListingSummary());
        WriteJson(Path.Combine(activeDir, $"{SessionId}.lock.json"), ActiveLock());

        var session = Assert.Single(_monitor.ReadVibe(SessionLogRoot));
        Assert.Equal("vibe:" + SessionId, session.Id);
    }

    /// <summary>A project folder named with spaces and letters outside ASCII keeps its name, as Grok's and Pi's do,
    /// instead of every such session showing up as "vibe".</summary>
    [Fact]
    public void AProjectFolderWithSpacesAndAccentsKeepsItsName()
    {
        var unifiedDir = Path.Combine(_root, "logs", "session", "unified", SessionId);
        Directory.CreateDirectory(unifiedDir);
        WriteJson(Path.Combine(unifiedDir, "listing-summary.json"), ListingSummary(cwd: "/home/me/Çalışma Alanı/Yeni Proje/"));

        var session = Assert.Single(_monitor.ReadVibe(SessionLogRoot));
        Assert.Equal("Yeni Proje", session.Project);
        Assert.Equal("yeni proje-" + SessionId[..6], session.Name);
    }

    private static void WriteJson(string path, object content)
    {
        File.WriteAllText(path, JsonSerializer.Serialize(content));
    }

    private static void Write(string path, string content)
    {
        File.WriteAllText(path, content);
    }

    private static object ListingSummary(string sessionId = SessionId, string? title = null, long? updatedAt = null, long createdAt = 1796461149385, string cwd = "/work/phonebox")
    {
        updatedAt ??= DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        return new
        {
            summary_version = 1,
            entry = new
            {
                session_id = sessionId,
                session = new
                {
                    id = sessionId,
                    title = title,
                    preview = "SECRET PREVIEW TEXT",
                    status = new { type = "running", activeTurnId = "turn-123" },
                    createdAt = createdAt,
                    updatedAt = updatedAt,
                    tokenUsage = new
                    {
                        inputTokens = 700L,
                        outputTokens = 300L,
                        totalTokens = 1000L,
                        cachedInputTokens = 50L
                    },
                    contextUsage = new { }
                },
                metadata = new
                {
                    cwd = cwd,
                    active_model = "mistral-large-4-0",
                    reasoning_effort = "medium",
                    completion_catalogue = JsonSerializer.Serialize(new { context_window = 128000L })
                }
            }
        };
    }

    private static object MetaJson(string sessionId = SessionId)
    {
        return new
        {
            session_id = sessionId,
            start_time = DateTimeOffset.UtcNow.AddHours(-1).ToUnixTimeMilliseconds(),
            end_time = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            environment = new { working_directory = "/work/phonebox" },
            config = new { active_model = "mistral-large-4-0", model_name = "mistral-large-4-0" }
        };
    }

    private static object ActiveLock(int pid = 4242, long acquiredAt = 1796461149385L)
    {
        return new
        {
            process_id = pid,
            acquired_at = acquiredAt.ToString(),
            session_id = SessionId
        };
    }
}
